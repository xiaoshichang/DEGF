using System.Collections.Generic;
using FixedNumerics;
using Moba.Battle;
using UnityEngine;
using static Moba.Battle.BattleAttackSampling;

namespace Moba.Client
{
    internal sealed partial class BattlePresentationCues
    {
        private readonly List<(GameplayCueInstance instance, GameplayCueParameters source, double start)> _instant = new();

        private void Pulse(GameplayCueConfig cue, GameplayCueEvent phase, in GameplayCueParameters source,
            double now, bool restoring)
        {
            if (cue == null || restoring && phase == GameplayCueEvent.OnActive)
            {
                return;
            }
            var instance = GameplayCueInstance.Begin(cue, phase, restoring);
            if (instance != null)
            {
                _instant.Add((instance, source, now));
            }
        }

        // 显式命中或刷新绑定优先。未单独指定时复用宿主 Cue 的 Executed。
        private void Execute(string id, in GameplayCueParameters source, double now, bool restoring) =>
            Pulse(Find(id), GameplayCueEvent.Executed, source, now, restoring);

        // 只用连续权威帧判断生命周期，预测、初次同步和断流恢复均不制造获得或移除事件。
        internal void Observe(BattleFrameState frame, BattleFrameState previous, bool restoring = false)
        {
            double now = frame.FrameID / (double)BattleInstance.FrameRate;
            foreach (ref readonly var item in frame.Events)
            {
                if (item.Type is not (BattleEventType.BasicAttackReleased or BattleEventType.SkillCommitted or BattleEventType.SkillHit))
                {
                    continue;
                }
                var ability = ResolveSource(frame.World, item.Source.Value, item.Slot, item.AbilityId, out int seat);
                ref readonly var state = ref frame.Heroes[seat];
                bool summoned = frame.World.TrySummon(item.Source.Value, out var unit);
                var action = summoned ? unit.Action : state.Action;
                bool hit = item.Type == BattleEventType.SkillHit;
                int target = -1;
                if (hit || item.Type == BattleEventType.BasicAttackReleased)
                {
                    target = HeroSlot(item.Target.Value);
                }
                else if (action.ActionSequence == item.ActionSequence && action.TargetId != 0)
                {
                    target = HeroSlot(action.TargetId);
                }
                var binding = _skills[ability.Id].Presentation;
                string id = hit ? binding?.Hit : binding?.Commit;
                if (item.ProjectileDefId != 0)
                {
                    var projectile = _projectiles[item.ProjectileDefId].Presentation;
                    id = projectile?.Hit ?? projectile?.Active;
                }
                bool basic = item.Type == BattleEventType.BasicAttackReleased;
                var position = summoned ? unit.Position : state.Position;
                var pose = BattlePresentationPose.ToPose(basic ? position : item.Point, summoned ? unit.Direction : state.Direction);
                var host = item.ProjectileDefId != 0 ? CueHost.Projectile : item.Slot == AbilitySlot.BasicAttack ? CueHost.Attack : CueHost.Ability;
                Execute(id, new GameplayCueParameters(host,
                    seat, seat, pose, pose.position, ability.Shape.Radius.ToFloat(), ability.Id, item.ActionSequence,
                    target, item.ProjectileDefId, item.ProjectileId), now, restoring);
            }
            // 联机首个逻辑步没有第 0 帧快照。只有从开局观看时才能从空状态推导首次激活。
            if (previous == null ? frame.FrameID != 1 : previous.FrameID + 1 != frame.FrameID)
            {
                return;
            }
            BattleHeroState initial = default;
            for (int i = 0; i < frame.Heroes.Length; ++i)
            {
                ref readonly var before = ref (previous == null ? ref initial : ref previous.Heroes[i]);
                ref readonly var after = ref frame.Heroes[i];
                var action = before.Action;
                if (action.ActionSequence != after.Action.ActionSequence || action.Phase != after.Action.Phase)
                {
                    if (action.CommandSeq != 0)
                    {
                        var pose = BattlePresentationPose.ToPose(after.Position, before.Direction);
                        var source = PhaseSource(i, action, pose);
                        Pulse(PhaseCue(i, action), GameplayCueEvent.Removed, source, now, restoring);
                        bool completed = now >= StepTime(action.PhaseStartTime + action.PhaseDuration);
                        if (action.Phase == AbilityPhase.Windup)
                        {
                            completed = false;
                            foreach (ref readonly var ev in frame.Events)
                            {
                                if (ev.Type is BattleEventType.SkillCommitted or BattleEventType.BasicAttackReleased &&
                                    ev.Source == _entities.HeroAt(i).EntityId &&
                                    ev.ActionSequence == action.ActionSequence)
                                {
                                    completed = true;
                                    break;
                                }
                            }
                        }
                        if (action.Phase == AbilityPhase.Dashing)
                        {
                            // 推行撞墙或目标免控会提早落地，同一动作继续执行或进入后摇均为正常结束。
                            completed = after.Action.ActionSequence == action.ActionSequence && after.Action.Phase is AbilityPhase.Recovery or AbilityPhase.Executing
                                || completed && after.Position == action.Point;
                            if (completed)
                            {
                                Execute(_phaseBindings[source.AbilityId]?.Land, source, now, restoring);
                            }
                        }
                        if (!completed)
                        {
                            Execute(_skills[source.AbilityId].Presentation?.Abort, source, now, restoring);
                        }
                    }
                    var entered = PhaseCue(i, after.Action);
                    if (entered != null)
                    {
                        Pulse(entered, GameplayCueEvent.OnActive, PhaseSource(i, after.Action,
                            BattlePresentationPose.ToPose(after.Position, after.Direction)), now, restoring);
                    }
                }
                ObserveBuffs(i, before, after, previous?.World ?? default, frame.World, now, restoring);
            }
            ObserveAreas(previous?.World ?? default, frame.World, now, restoring);
            ObserveProjectiles(previous?.World ?? default, frame.World, frame, now, restoring);
        }

        private void ObserveAreas(in BattleWorldState before, in BattleWorldState after, double now, bool restoring)
        {
            int a = 0, b = 0;
            while (a < before.AreaCount || b < after.AreaCount)
            {
                var old = a < before.AreaCount ? before.AreaAt(a) : default;
                var next = b < after.AreaCount ? after.AreaAt(b) : default;
                if (old.Id == next.Id)
                {
                    ++a;
                    ++b;
                    continue;
                }
                bool entered = old.Id == 0 || next.Id != 0 && next.Id < old.Id;
                if (entered) ++b;
                else ++a;

                var area = entered ? next : old;
                if (!AreaVisible(entered ? after : before, area)) continue;
                var cue = Find(_areas[area.AreaDefId].Presentation?.Active);
                // 移除时来源可能已经随最后一个区域一起离场，必须从前一帧解析。
                Pulse(cue, entered ? GameplayCueEvent.OnActive : GameplayCueEvent.Removed,
                    AreaSource(entered ? after : before, area), now, restoring);
            }
        }

        // 按 ID 比较单个 Buff。共享 Cue 只合并持续生命周期，刷新和显式 remove 仍逐个触发。
        private void ObserveBuffs(int slot, in BattleHeroState before, in BattleHeroState after,
            in BattleWorldState previous, in BattleWorldState current, double now, bool restoring)
        {
            int a = 0, b = 0;
            while (a < before.BuffCount || b < after.BuffCount)
            {
                var old = a < before.BuffCount ? before.Buff(a) : default;
                var next = b < after.BuffCount ? after.Buff(b) : default;
                bool entered = old.Id == 0 || next.Id != 0 && next.Id < old.Id;
                bool removed = next.Id == 0 || old.Id != 0 && old.Id < next.Id;
                if (!entered)
                {
                    ++a;
                }
                if (!removed)
                {
                    ++b;
                }
                if (!entered && !removed && next.End <= old.End && next.Stacks == old.Stacks)
                {
                    continue;
                }
                var buff = removed ? old : next;
                var layers = _buffs[buff.BuffId].cues;
                if (layers.Length == 0)
                {
                    continue;
                }
                var source = BuffSource(removed ? previous : current, slot, buff,
                    BattlePresentationPose.ToPose(after.Position, after.Direction));
                foreach (var binding in layers)
                {
                    if (!entered && !removed)
                    {
                        Execute(binding.Refresh ?? binding.Active, source, now, restoring);
                        continue;
                    }
                    var cue = Find(binding.Active);
                    if (cue?.InstancingPolicy != CueInstancingPolicy.PerOwner || OwnerCueChanged(slot, cue, buff, before, after))
                    {
                        Pulse(cue, entered ? GameplayCueEvent.OnActive : GameplayCueEvent.Removed, source, now, restoring);
                    }
                    if (removed)
                    {
                        Execute(binding.Remove, source, now, restoring);
                    }
                }
            }
        }

        // 比较完整端点，同帧替换来源保持连续。同时增减多个来源时只由最小 ID 触发一次。
        private bool OwnerCueChanged(int slot, GameplayCueConfig cue, in BattleBuffState buff,
            in BattleHeroState before, in BattleHeroState after)
        {
            var prior = FirstOwnerBuff(before, cue);
            var current = FirstOwnerBuff(after, cue);
            if (prior.Id == 0 && current.Id == buff.Id)
            {
                _ownerOrigins[(slot, cue)] = (buff.Id, StepTime(buff.Start));
                return true;
            }
            if (current.Id != 0 || prior.Id != buff.Id)
            {
                return false;
            }
            _ownerOrigins.Remove((slot, cue));
            return true;
        }

        private BattleBuffState FirstOwnerBuff(in BattleHeroState state, GameplayCueConfig cue)
        {
            for (int i = 0; i < state.BuffCount; ++i)
            {
                var buff = state.Buff(i);
                foreach (var binding in _buffs[buff.BuffId].cues)
                {
                    if (binding.Active == cue.Id)
                    {
                        return buff;
                    }
                }
            }
            return default;
        }

        private void ObserveProjectiles(in BattleWorldState before, in BattleWorldState after,
            BattleFrameState frame, double now, bool restoring)
        {
            int a = 0, b = 0;
            while (a < before.ProjectileCount || b < after.ProjectileCount)
            {
                var old = a < before.ProjectileCount ? before.ProjectileAt(a) : default;
                var next = b < after.ProjectileCount ? after.ProjectileAt(b) : default;
                if (old.Id == next.Id)
                {
                    ++a;
                    ++b;
                    continue;
                }
                bool entered = old.Id == 0 || next.Id != 0 && next.Id < old.Id;
                if (entered)
                {
                    ++b;
                }
                else
                {
                    ++a;
                }
                var shot = entered ? next : old;
                var cue = ProjectileCue(shot);
                var phase = entered ? GameplayCueEvent.OnActive : GameplayCueEvent.Removed;
                string destroy = !entered ?
                    _projectiles[shot.ProjectileDefId].Presentation?.Destroy : null;
                if ((cue == null || cue.Actions(phase).Length == 0) && string.IsNullOrEmpty(destroy))
                {
                    continue;
                }
                var ability = ResolveSource(entered ? after : before, shot.SourceId, shot.Slot, shot.AbilityId, out int slot);
                var point = shot.Position;
                var direction = shot.Step;
                if (shot.TargetId != 0)
                {
                    var target = Destination(shot.TargetId, frame.Heroes, after, point);
                    direction = target - point;
                    if (!entered)
                    {
                        point = FixedVector2.MoveTowards(point, target, ability.Graph.GetProjectile(shot.ProjectileDefId).Speed / BattleInstance.FrameRate);
                    }
                }
                else if (!entered)
                {
                    point += shot.Step;
                }
                if (!entered)
                {
                    foreach (ref readonly var ev in frame.Events)
                    {
                        if (ev.ProjectileDestroyed && ev.ProjectileId == shot.Id && ev.Source.Value == shot.SourceId &&
                            ev.ActionSequence == shot.ActionSequence && ev.ProjectileDefId == shot.ProjectileDefId)
                        {
                            point = ev.Point;
                            break;
                        }
                    }
                }
                var pose = BattlePresentationPose.ToPose(point, direction == FixedVector2.Zero ? frame.Heroes[slot].Direction : direction);
                var source = ProjectileSource(slot, ability, shot, pose);
                Pulse(cue, phase, source, now, restoring);
                if (!entered)
                {
                    Execute(destroy, source, now, restoring);
                }
            }
        }

        internal void Clear()
        {
            BeginFrame();
            foreach (var instance in _active.Values)
            {
                instance.End();
            }
            _active.Clear();
            foreach (var item in _instant)
            {
                item.instance.End();
            }
            _instant.Clear();
            _ownerOrigins.Clear();
        }

        // 跳转只补采样仍可见的视觉动作。过往声音、自定义回调和震屏不重发。
        internal void Restore(ClientBattleReplay replay, int step)
        {
            float history = 0;
            foreach (var cue in _catalog.Cues)
            {
                foreach (var action in cue.Executed)
                {
                    history = Mathf.Max(history, action.Start + action.Duration);
                }
                foreach (var action in cue.Removed)
                {
                    history = Mathf.Max(history, action.Start + action.Duration);
                }
            }
            int first = Mathf.Max(1, step - Mathf.CeilToInt(history * BattleInstance.FrameRate));
            for (int i = first; i <= step; ++i)
            {
                Observe(replay.ReadState((ulong)i), replay.ReadState((ulong)(i - 1)), true);
            }

            var heroes = replay.ReadState((ulong)step).Heroes;
            for (int slot = 0; slot < heroes.Length; ++slot)
            {
                ref readonly var state = ref heroes[slot];
                // 共享 Cue 可能比当前所有来源都早。沿各来源生效前一帧回溯，无需重放沿途事件。
                for (int i = 0; i < state.BuffCount; ++i)
                {
                    var current = state.Buff(i);
                    foreach (var binding in _buffs[current.BuffId].cues)
                    {
                        var buff = current;
                        var cue = Find(binding.Active);
                        if (cue?.InstancingPolicy != CueInstancingPolicy.PerOwner || _ownerOrigins.ContainsKey((slot, cue)))
                        {
                            continue;
                        }
                        while (buff.Start > 0)
                        {
                            ulong start = (ulong)FixedMath.Ceil(buff.Start * BattleInstance.FrameRate).ToLong();
                            var prior = FirstOwnerBuff(replay.ReadState(start - 1).Heroes[slot], cue);
                            if (prior.Id == 0)
                            {
                                break;
                            }
                            buff = prior;
                        }
                        _ownerOrigins.Add((slot, cue), (buff.Id, StepTime(buff.Start)));
                    }
                }
            }
        }
    }
}
