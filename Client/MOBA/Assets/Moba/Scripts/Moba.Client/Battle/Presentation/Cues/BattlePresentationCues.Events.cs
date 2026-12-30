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
                var caster = _entities.GetHero(item.Source);
                ref readonly var state = ref frame.Heroes[caster.Slot];
                var ability = caster.Definition.Resolve(item.Slot, item.AbilityId);
                bool hit = item.Type == BattleEventType.SkillHit;
                int target = -1;
                if (hit || item.Type == BattleEventType.BasicAttackReleased)
                {
                    target = _entities.GetHero(item.Target).Slot;
                }
                else if (state.Action.ActionSequence == item.ActionSequence && state.Action.TargetId != 0)
                {
                    target = HeroSlot(state.Action.TargetId);
                }
                var binding = _skills[ability.Id].Presentation;
                string id = hit ? binding?.Hit : binding?.Commit;
                if (item.NodeId != 0)
                {
                    var projectile = Binding(ability.Id, item.NodeId);
                    id = projectile?.Hit ?? projectile?.Active;
                }
                bool basic = item.Type == BattleEventType.BasicAttackReleased;
                var pose = BattlePresentationPose.ToPose(basic ? state.Position : item.Point, state.Direction);
                var host = item.NodeId != 0 ? CueHost.Projectile : item.Slot == AbilitySlot.BasicAttack ? CueHost.Attack : CueHost.Ability;
                Execute(id, new GameplayCueParameters(host,
                    caster.Slot, caster.Slot, pose, pose.position, ability.Shape.Radius.ToFloat(), ability.Id, item.ActionSequence,
                    target, item.NodeId, item.DestroyedProjectileId), now, restoring);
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
                            // 推行撞墙或目标免控会提早落地，同一动作进入后摇即视为正常结束。
                            completed = after.Action.ActionSequence == action.ActionSequence && after.Action.Phase == AbilityPhase.Recovery
                                || completed && after.Position == action.Point;
                            if (completed)
                            {
                                Execute(_phaseNodes[source.AbilityId].Presentation?.Land, source, now, restoring);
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
                int oldArea = 0, newArea = 0;
                while (oldArea < before.AreaCount || newArea < after.AreaCount)
                {
                    var left = oldArea < before.AreaCount ? before.Area(oldArea) : default;
                    var right = newArea < after.AreaCount ? after.Area(newArea) : default;
                    if (left.Id != right.Id)
                    {
                        bool added = left.Id == 0 || right.Id != 0 && right.Id < left.Id;
                        var area = added ? right : left;
                        Pulse(Find(Binding(area.AbilityId, area.NodeId)?.Active),
                            added ? GameplayCueEvent.OnActive : GameplayCueEvent.Removed, AreaSource(i, area, after), now, restoring);
                        if (added)
                        {
                            ++newArea;
                        }
                        else
                        {
                            _areaOrigins.Remove(area.Id);
                            ++oldArea;
                        }
                    }
                    else
                    {
                        ++oldArea;
                        ++newArea;
                    }
                }
                ObserveBuffs(i, before, after, now, restoring);
                ObserveProjectiles(i, before, after, frame, now, restoring);
            }
        }

        // 按 ID 比较单个 Buff。共享 Cue 只合并持续生命周期，刷新和显式 remove 仍逐个触发。
        private void ObserveBuffs(int slot, in BattleHeroState before, in BattleHeroState after, double now, bool restoring)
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
                var source = BuffSource(slot, buff, BattlePresentationPose.ToPose(after.Position, after.Direction));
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

        private void ObserveProjectiles(int slot, in BattleHeroState before, in BattleHeroState after,
            BattleFrameState frame, double now, bool restoring)
        {
            int a = 0, b = 0;
            while (a < before.ProjectileCount || b < after.ProjectileCount)
            {
                var old = a < before.ProjectileCount ? before.Projectile(a) : default;
                var next = b < after.ProjectileCount ? after.Projectile(b) : default;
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
                string destroy = !entered && shot.NodeId != 0 ?
                    Binding(shot.AbilityId, shot.NodeId)?.Destroy : null;
                if ((cue == null || cue.Actions(phase).Length == 0) && string.IsNullOrEmpty(destroy))
                {
                    continue;
                }
                var point = shot.Position;
                var direction = shot.Step;
                if (shot.TargetId != 0)
                {
                    ref readonly var target = ref frame.Heroes[HeroSlot(shot.TargetId)];
                    direction = target.Position - point;
                    if (!entered)
                    {
                        point = ProjectilePosition(shot, after, target,
                            _entities.HeroAt(slot).Definition.Resolve(shot.Slot, shot.AbilityId).Graph.ProjectileSpeed(shot.NodeId), 1);
                    }
                }
                else if (!entered)
                {
                    point += shot.Step;
                    foreach (ref readonly var ev in frame.Events)
                    {
                        if (ev.DestroyedProjectileId == shot.Id && ev.Source == _entities.HeroAt(slot).EntityId &&
                            ev.ActionSequence == shot.ActionSequence && ev.NodeId == shot.NodeId)
                        {
                            point = ev.Point;
                            break;
                        }
                    }
                }
                var pose = BattlePresentationPose.ToPose(point, direction == FixedVector2.Zero ? after.Direction : direction);
                var source = ProjectileSource(slot, shot, pose);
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
            _areaOrigins.Clear();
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
                // 区域的创建可能早于瞬时动作回溯窗口，直接读取创建帧恢复朝向。
                for (int i = 0; i < state.AreaCount; ++i)
                {
                    var area = state.Area(i);
                    if (!_areaOrigins.ContainsKey(area.Id))
                    {
                        ulong start = (ulong)FixedMath.Ceil(area.Start * BattleInstance.FrameRate).ToLong();
                        var direction = replay.ReadState(start).Heroes[slot].Direction;
                        _areaOrigins.Add(area.Id, BattlePresentationPose.ToPose(area.Center, direction));
                    }
                }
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
