using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;
using Moba.Battle;
using Moba.Share.Data;
using UnityEngine;
using CueKey = System.ValueTuple<Moba.Client.GameplayCueConfig, Moba.Client.CueHost, int, uint, Moba.Battle.AbilityPhase>;
using static Moba.Battle.BattleAttackSampling;

namespace Moba.Client
{
    /// <summary>根据当前快照维护持续 Cue 实例，瞬时表现由事件游标按逻辑帧交付。不持有历史帧。</summary>
    internal sealed partial class BattlePresentationCues
    {
        private readonly BattlePresentationSceneView _scene;
        private readonly BattlePresentationEntityViews _entities;
        private readonly PresentationCueCatalog _catalog;
        private readonly Dictionary<string, GameplayCueConfig> _cues = new();
        private readonly IReadOnlyDictionary<int, AbilityConfig> _skills;
        private readonly Dictionary<int, PresentationBindings> _phaseBindings = new();
        private readonly IReadOnlyDictionary<int, ProjectileConfig> _projectiles;
        private readonly IReadOnlyDictionary<int, AreaConfig> _areas;
        internal const string Venom = "Cue.Buff.Venom", Bleed = "Cue.Buff.Bleed", BladeMark = "Cue.Buff.BladeMark",
            FistMark = "Cue.Buff.FistMark";
        private readonly HashSet<int> _stealth = new();
        private readonly HashSet<int> _revealed = new();
        private readonly Dictionary<int, (BattleTag control, Sprite icon, string mark, PresentationBindings[] cues)> _buffs = new();
        private readonly Dictionary<BattleTag, Sprite> _controls = new();
        private Dictionary<CueKey, GameplayCueInstance> _active = new(), _next = new();
        // 同一持有者的连续激活区间保留首次实例和起点。当前来源、剩余时间每帧取自快照。
        private readonly Dictionary<(int slot, GameplayCueConfig cue), (uint id, double start)> _ownerOrigins = new();
        private readonly Dictionary<GameplayCueConfig, BattleBuffState> _ownerBuffs = new();

        internal BattlePresentationCues(BattlePresentationSceneView scene, BattlePresentationEntityViews entities)
        {
            _scene = scene;
            _entities = entities;
            _catalog = scene.Load<PresentationCueCatalog>(PresentationCueCatalog.AssetPath);
            if (_catalog.Validate() is string error)
            {
                throw new InvalidOperationException(error);
            }
            foreach (var cue in _catalog.Cues)
            {
                _cues.Add(cue.Id, cue);
            }
            var config = ((MobaGameInstance)GameInstance.Instance).Config;
            _skills = config.Abilities;
            _projectiles = config.Projectiles;
            _areas = config.Areas;
            var icons = new Dictionary<string, Sprite>();
            foreach (var skill in _skills.Values)
            {
                if (skill.Graph == null)
                {
                    continue;
                }
                foreach (var node in skill.Graph.Nodes)
                {
                    if (node.Type is nameof(AbilityNodeKind.Dash) or nameof(AbilityNodeKind.Channel))
                    {
                        _phaseBindings.Add(skill.Id, node.Presentation);
                    }
                }
            }
            foreach (var buff in config.Buffs.Values)
            {
                var definition = config.BuffDefinitions[buff.Id];
                var control = definition.ControlTag.GetValueOrDefault();
                var rule = control.IsValid ? config.StatusRules[control] : null;
                Sprite icon = null;
                if (!string.IsNullOrEmpty(rule?.IconPath) && !icons.TryGetValue(rule.IconPath, out icon))
                {
                    icon = scene.Load<Sprite>(rule.IconPath);
                    icons.Add(rule.IconPath, icon);
                }
                if (icon != null) _controls[control] = icon;
                var active = buff.Presentation?.Active;
                if (definition.Tags.HasTag(BattleTags.State_Stealth))
                {
                    _stealth.Add(buff.Id);
                }
                if (definition.Tags.HasTag(BattleTags.State_Revealed))
                    _revealed.Add(buff.Id);
                var mark = active is Venom or Bleed or BladeMark or FistMark ? active : null;
                _buffs.Add(buff.Id, (control, icon, mark, BuffBindings(rule?.Presentation, buff.Presentation)));
            }
        }

        // 每个 Buff 只组合一次。状态与 Buff各自保留刷新和移除动作，同一个持续 Cue 只启动一次。
        private static PresentationBindings[] BuffBindings(PresentationBindings status, PresentationBindings skill)
        {
            if (status == null)
            {
                return skill == null ? Array.Empty<PresentationBindings>() : new[] { skill };
            }
            if (skill == null)
            {
                return new[] { status };
            }
            if (skill.Active != null && skill.Active == status.Active)
            {
                skill = new PresentationBindings { Refresh = skill.Refresh, Remove = skill.Remove };
            }
            return new[] { status, skill };
        }

        private GameplayCueConfig Find(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }
            if (_cues.TryGetValue(id, out var cue))
            {
                return cue;
            }
            Debug.LogError($"Unknown PresentationCue: {id}");
            _cues.Add(id, null);
            return null;
        }

        // 先收集动画覆盖，再按本帧最终的骨骼位置挂接特效。
        internal void Render(in BattlePresentationFrame frame, int predictedSlot, float playbackRate)
        {
            BeginFrame();
            var world = frame.VisibleWorld;
            var states = frame.RenderAlpha >= 1 ? frame.NextHeroes : frame.Heroes;
            for (int i = 0; i < states.Length; ++i)
            {
                ref readonly var state = ref states[i];
                if (state.Action.Phase != AbilityPhase.Dashing || i != frame.PredictedSlot)
                {
                    SamplePhase(i, state, frame.RenderSeconds);
                }
                if (i == frame.PredictedSlot)
                {
                    ref readonly var local = ref (frame.LocalAlpha < 1 ? ref frame.PredictedPrevious : ref frame.PredictedCurrent);
                    if (local.Action.Phase == AbilityPhase.Dashing)
                    {
                        SamplePhase(i, local, frame.PredictedSeconds);
                    }
                }
                SampleBuffs(i, state, world, frame.RenderSeconds);
            }
            for (int i = 0; i < world.AreaCount; ++i)
            {
                var area = world.AreaAt(i);
                if (!AreaVisible(world, area)) continue;
                var cue = Find(_areas[area.AreaDefId].Presentation?.Active);
                if (cue != null)
                {
                    Sustain(cue, AreaSource(world, area), frame.RenderSeconds, StepTime(area.Start), StepTime(area.End));
                }
            }
            foreach (var summon in _entities.Summons)
            {
                world.TrySummon(summon.EntityId.Value, out var state);
                summon.SetLift(state.HasStatus(BattleTags.State_Control_Knockup) ? 1.1f : 0);
                summon.StatusIcons.Clear();
                foreach (var control in _controls)
                {
                    if (state.HasStatus(control.Key)) summon.AddStatusIcon(control.Key.Name, control.Value);
                }
            }
            for (int i = 0; i < world.ProjectileCount; ++i)
            {
                Projectile(frame, world.ProjectileAt(i));
            }
            // 本帧仍可见的宿主已移至 _next。结束旧实例后才挂接新动作，特效可当帧复用。
            foreach (var instance in _active.Values)
            {
                instance.End();
            }
            _active.Clear();
            (_active, _next) = (_next, _active);

            // 按权威事件顺序采样，同一英雄的动画或同一属性发生重叠时后提交的动作优先。
            int retained = 0;
            for (int i = 0; i < _instant.Count; ++i)
            {
                var item = _instant[i];
                if (item.instance.Sample(this, item.source, frame.RenderSeconds - item.start, 0))
                {
                    _instant[retained++] = item;
                }
                else
                {
                    item.instance.End();
                }
            }
            if (retained < _instant.Count)
            {
                _instant.RemoveRange(retained, _instant.Count - retained);
            }
            _entities.SampleAnimations(frame, predictedSlot, _animations);
            ApplyActions(playbackRate);
        }

        private int HeroSlot(uint id) => _entities.HeroSlot(id);

        private Pose Actor(int slot)
        {
            var root = _entities.HeroAt(slot).Root;
            return new Pose(root.position, root.rotation);
        }

        private GameplayCueConfig PhaseCue(int slot, BattleActionState action)
        {
            if (action.CommandSeq == 0)
            {
                return null;
            }
            int id = action.AbilityId;
            var binding = _skills[id].Presentation;
            return Find(action.Phase switch
            {
                AbilityPhase.Windup => binding?.Windup,
                AbilityPhase.Recovery => binding?.Recovery,
                AbilityPhase.Dashing or AbilityPhase.Channeling => _phaseBindings[id]?.Active,
                _ => null
            });
        }

        private GameplayCueParameters PhaseSource(int slot, BattleActionState action, Pose pose)
        {
            var ability = _entities.HeroAt(slot).Definition.Resolve(action.Slot, action.AbilityId);
            bool dash = action.Phase == AbilityPhase.Dashing;
            var host = action.Slot == AbilitySlot.BasicAttack ? CueHost.Attack : dash ? CueHost.Dash : CueHost.Ability;
            return new GameplayCueParameters(host, slot, slot, pose,
                BattlePresentationPose.ToWorld(action.Point), ability.Shape.Radius.ToFloat(), ability.Id, action.ActionSequence,
                action.TargetId == 0 ? -1 : HeroSlot(action.TargetId));
        }

        // 阵营和英雄专属表现按主人席位解析，技能、发射点和飞行轨迹仍归实际来源。
        private Ability ResolveSource(in BattleWorldState world, uint source, AbilitySlot slot, int abilityId, out int seat)
        {
            if (world.TryOrigin(source, out var origin))
            {
                seat = HeroSlot(origin.OwnerId);
                return _entities.HeroAt(seat).Definition.Summons[origin.DefinitionId].Resolve(slot, abilityId);
            }
            seat = HeroSlot(source);
            return _entities.HeroAt(seat).Definition.Resolve(slot, abilityId);
        }

        private bool AreaVisible(in BattleWorldState world, in BattleAreaState area)
        {
            if (!_areas[area.AreaDefId].AllyOnly) return true;
            ResolveSource(world, area.SourceId, area.Slot, area.AbilityId, out int slot);
            return _entities.HeroAt(slot).TeamId == _entities.LocalHero.TeamId;
        }

        private GameplayCueParameters AreaSource(in BattleWorldState world, in BattleAreaState area)
        {
            var ability = ResolveSource(world, area.SourceId, area.Slot, area.AbilityId, out int seat);
            var origin = area.Direction == default
                ? new Pose(BattlePresentationPose.ToWorld(area.Center), Quaternion.identity)
                : BattlePresentationPose.ToPose(area.Center, area.Direction);
            var config = _areas[area.AreaDefId];
            return new GameplayCueParameters(CueHost.Area, seat, seat, origin, origin.position,
                (float)config.Radius, area.AbilityId, 0, definitionId: area.AreaDefId, instanceId: area.Id,
                launchPosition: ability.TargetType == AbilityTargetType.Point
                    ? BattlePresentationPose.ToWorld(area.Center - area.Direction) : origin.position,
                duration: (float)config.Duration, activationDelay: (float)config.ActivationDelay, innerRadius: ability.Shape.InnerRadius.ToFloat());
        }

        private GameplayCueParameters BuffSource(in BattleWorldState world, int slot, BattleBuffState buff, Pose pose)
        {
            var ability = ResolveSource(world, buff.SourceId, buff.Slot, buff.AbilityId, out int seat);
            return new GameplayCueParameters(CueHost.Buff, seat, slot, pose, pose.position, ability.Shape.Radius.ToFloat(),
                ability.Id, 0, slot, buff.BuffId, buff.Id, buff.Stacks);
        }

        private void SampleBuffs(int slot, in BattleHeroState state, in BattleWorldState world, double seconds)
        {
            var hero = _entities.HeroAt(slot);
            bool stealth = false, revealed = false;
            float lift = 0;
            for (int i = 0; i < state.BuffCount; ++i)
            {
                var buff = state.Buff(i);
                stealth |= _stealth.Contains(buff.BuffId);
                revealed |= _revealed.Contains(buff.BuffId);
                if (_buffs[buff.BuffId].control == BattleTags.State_Control_Knockup)
                {
                    float t = Mathf.Clamp01((float)((seconds - StepTime(buff.Start)) / (buff.End - buff.Start).ToDouble()));
                    lift = Mathf.Max(lift, 6 * t * (1 - t));
                }
            }
            hero.SetLift(lift);
            hero.SetStealth(stealth && !revealed, _entities.LocalHero.TeamId);
            hero.StatusIcons.Clear();
            if (state.BuffCount == 0)
            {
                return;
            }
            var pose = Actor(slot);
            _ownerBuffs.Clear();
            for (int i = 0; i < state.BuffCount; ++i)
            {
                var buff = state.Buff(i);
                var binding = _buffs[buff.BuffId];
                if (binding.mark != null)
                {
                    // 同英雄对局只显示本人施加的层数。
                    uint owner = world.TryOrigin(buff.SourceId, out var origin) ? origin.OwnerId : buff.SourceId;
                    var caster = _entities.GetHero(new BattleEntityId(owner));
                    if (caster == _entities.LocalHero || caster.Definition.Id != _entities.LocalHero.Definition.Id)
                    {
                        hero.AddStatusIcon(binding.mark, null, buff.Stacks);
                    }
                }
                if (binding.icon != null)
                {
                    hero.AddStatusIcon(binding.control.Name, binding.icon);
                }
                foreach (var layer in binding.cues)
                {
                    var cue = Find(layer.Active);
                    if (cue == null)
                    {
                        continue;
                    }
                    if (cue.InstancingPolicy == CueInstancingPolicy.PerInstance)
                    {
                        Sustain(cue, BuffSource(world, slot, buff, pose), seconds, StepTime(buff.Start), StepTime(buff.End));
                        continue;
                    }
                    // 快照按 ID 排序，最早仍存活的来源提供参数，负 Start 按最晚到期时间倒推。
                    if (!_ownerBuffs.TryGetValue(cue, out var first))
                    {
                        _ownerBuffs.Add(cue, buff);
                    }
                    else if (buff.End > first.End)
                    {
                        first.End = buff.End;
                        _ownerBuffs[cue] = first;
                    }
                }
            }
            foreach (var (cue, buff) in _ownerBuffs)
            {
                if (!_ownerOrigins.TryGetValue((slot, cue), out var origin))
                {
                    // 中途加入时，第一份快照只提供当前仍存活的来源。
                    origin = (buff.Id, StepTime(buff.Start));
                    _ownerOrigins.Add((slot, cue), origin);
                }
                Sustain(cue, BuffSource(world, slot, buff, pose), seconds, origin.start, StepTime(buff.End), ownerInstance: origin.id);
            }
        }

        private void SamplePhase(int slot, in BattleHeroState state, double seconds)
        {
            var action = state.Action;
            var cue = PhaseCue(slot, action);
            if (cue == null)
            {
                return;
            }
            var pose = Actor(slot);
            if (action.Phase == AbilityPhase.Dashing)
            {
                pose.rotation = Quaternion.LookRotation(BattlePresentationPose.ToWorld(state.Direction));
            }
            Sustain(cue, PhaseSource(slot, action, pose), seconds, StepTime(action.PhaseStartTime),
                StepTime(action.PhaseStartTime + action.PhaseDuration), action.Phase);
        }

        // 首次看见宿主时触发 WhileActive。后续只更新姿态与绝对时间，刷新或预测校正可改变结束时间。
        private void Sustain(GameplayCueConfig cue, in GameplayCueParameters source, double seconds, double start, double end,
            AbilityPhase stage = default, uint ownerInstance = 0)
        {
            uint id = source.InstanceId != 0 ? source.InstanceId : source.ActionSequence;
            if (ownerInstance != 0)
            {
                id = ownerInstance;
            }
            CueKey key = (cue, source.Host, source.Owner, id, stage);
            if (!_active.Remove(key, out var instance))
            {
                if (cue.WhileActive.Length == 0)
                {
                    return;
                }
                instance = GameplayCueInstance.Begin(cue, GameplayCueEvent.WhileActive);
            }
            _next.Add(key, instance);
            instance.Sample(this, source, seconds - start, end - start);
        }
    }
}
