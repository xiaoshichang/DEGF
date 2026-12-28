using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;
using Moba.Battle;
using Moba.Share.Data;
using UnityEngine;
using Object = UnityEngine.Object;
using static Moba.Battle.BattleAttackSampling;

namespace Moba.Client
{
    /// <summary>持续表现直接采样当前快照，瞬时表现由事件游标按逻辑帧交付。只保存值，不持有历史帧。</summary>
    internal sealed partial class BattleCuePlayer
    {
        private readonly BattleSceneView _scene;
        private readonly BattleHeroPresentation _heroes;
        private readonly IReadOnlyList<HeroInitData> _initial;
        private readonly PresentationCueCatalog _catalog;
        private readonly Dictionary<string, GameplayCueConfig> _cues = new();
        private readonly IReadOnlyDictionary<int, AbilityConfig> _skills;
        private readonly Dictionary<int, AbilityNodeConfig> _dashes = new();
        private readonly Dictionary<(int skill, int node), PresentationBindings> _bindings = new();
        private readonly Dictionary<uint, int> _slots = new();
        private readonly Dictionary<(int slot, string socket), Transform> _sockets = new();
        private readonly Dictionary<GameObject, Pool> _pools = new();
        // 同一持有者的连续激活区间保留首次实例和起点。当前来源、剩余时间每帧取自快照。
        private readonly Dictionary<(int slot, GameplayCueConfig cue), (uint id, double start)> _ownerOrigins = new();
        private readonly Dictionary<GameplayCueConfig, BattleBuffState> _ownerBuffs = new();

        internal BattleCuePlayer(BattleSceneView scene, IReadOnlyList<HeroInitData> initial, BattleHeroPresentation heroes)
        {
            _scene = scene;
            _heroes = heroes;
            _initial = initial;
            _catalog = scene.Load<PresentationCueCatalog>(PresentationCueCatalog.AssetPath);
            if (_catalog.Validate() is string error) throw new InvalidOperationException(error);
            foreach (var cue in _catalog.Cues) _cues.Add(cue.Id, cue);
            foreach (var hero in initial) _slots.Add(hero.EntityId.Value, hero.Seat.SeatId - 1);
            _skills = ((MobaGameInstance)GameInstance.Instance).Config.Abilities;
            foreach (var skill in _skills.Values)
            {
                if (skill.Graph == null) continue;
                foreach (var node in skill.Graph.Nodes)
                {
                    if (node.Type == nameof(AbilityNodeKind.Dash)) _dashes.Add(skill.Id, node);
                    if (node.Presentation != null) _bindings.Add((skill.Id, node.Id), node.Presentation);
                }
            }
        }

        private PresentationBindings Binding(int ability, int node) =>
            _bindings.TryGetValue((ability, node), out var binding) ? binding : null;

        private GameplayCueConfig Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (_cues.TryGetValue(id, out var cue)) return cue;
            Debug.LogError($"Unknown PresentationCue: {id}");
            _cues.Add(id, null);
            return null;
        }

        // 先收集动画覆盖，再按本帧最终的骨骼位置挂接特效。
        internal void Render(in BattlePresentationFrame frame, int predictedSlot, float playbackRate)
        {
            BeginFrame();
            var states = frame.RenderAlpha >= 1 ? frame.NextHeroes : frame.Heroes;
            for (int i = 0; i < states.Length; ++i)
            {
                ref readonly var state = ref states[i];
                if (state.Action.Phase != AbilityPhase.Dashing || i != frame.PredictedSlot)
                    SamplePhase(i, state, frame.RenderSeconds);
                if (i == frame.PredictedSlot)
                {
                    ref readonly var local = ref (frame.LocalAlpha < 1 ? ref frame.PredictedPrevious : ref frame.PredictedCurrent);
                    if (local.Action.Phase == AbilityPhase.Dashing) SamplePhase(i, local, frame.PredictedSeconds);
                }
                SampleBuffs(i, state, frame.RenderSeconds);
                for (int j = 0; j < state.ProjectileCount; ++j)
                    Projectile(frame, i, state, state.Projectile(j));
            }
            // 按权威事件顺序采样，同一英雄的动画或同一属性发生重叠时后提交的动作优先。
            int retained = 0;
            for (int i = 0; i < _instant.Count; ++i)
            {
                var item = _instant[i];
                if (Schedule(item.actions, item.phase, item.source, frame.RenderSeconds - item.start,
                    0, item.serial, item.restored)) _instant[retained++] = item;
            }
            if (retained < _instant.Count) _instant.RemoveRange(retained, _instant.Count - retained);
            _heroes.SampleAnimations(frame, predictedSlot, _animations);
            ApplyActions(playbackRate);
            foreach (var pool in _pools.Values) pool.Finish();
        }

        private Pose Actor(int slot)
        {
            var root = _heroes.HeroRoot(slot);
            return new Pose(root.position, root.rotation);
        }

        private GameplayCueConfig PhaseCue(int slot, BattleActionState action)
        {
            if (action.CommandSeq == 0) return null;
            int id = action.AbilityId;
            var binding = _skills[id].Presentation;
            return Find(action.Phase switch
            {
                AbilityPhase.Windup => binding?.Windup,
                AbilityPhase.Recovery => binding?.Recovery,
                AbilityPhase.Dashing => _dashes[id].Presentation?.Active,
                _ => null
            });
        }

        private GameplayCueParameters PhaseSource(int slot, BattleActionState action, Pose pose)
        {
            var ability = _initial[slot].Definition.Resolve(action.Slot, action.AbilityId);
            bool dash = action.Phase == AbilityPhase.Dashing;
            var host = action.Slot == AbilitySlot.BasicAttack ? CueHost.Attack : dash ? CueHost.Dash : CueHost.Ability;
            return new GameplayCueParameters(host, slot, slot, pose,
                BattleHeroPose.ToWorld(action.Point), ability.Shape.Radius.ToFloat(), ability.Id, action.ActionSequence,
                action.TargetId == 0 ? -1 : _slots[action.TargetId], dash ? _dashes[ability.Id].Id : 0);
        }

        private GameplayCueParameters BuffSource(int slot, BattleBuffState buff, Pose pose)
        {
            int caster = _slots[buff.SourceId];
            var ability = _initial[caster].Definition.Resolve(buff.Slot, buff.AbilityId);
            return new GameplayCueParameters(CueHost.Buff, caster, slot, pose, pose.position, ability.Shape.Radius.ToFloat(),
                ability.Id, 0, slot, buff.NodeId, buff.Id, buff.Stacks);
        }

        private void SampleBuffs(int slot, in BattleHeroState state, double seconds)
        {
            if (state.BuffCount == 0) return;
            var pose = Actor(slot);
            _ownerBuffs.Clear();
            for (int i = 0; i < state.BuffCount; ++i)
            {
                var buff = state.Buff(i);
                var cue = Find(Binding(buff.AbilityId, buff.NodeId)?.Active);
                if (cue == null) continue;
                if (cue.InstancingPolicy == CueInstancingPolicy.PerInstance)
                {
                    Sustain(cue, BuffSource(slot, buff, pose), seconds, StepTime(buff.Start), StepTime(buff.End));
                    continue;
                }
                // 快照按 ID 排序，最早仍存活的来源提供参数，负 Start 按最晚到期时间倒推。
                if (!_ownerBuffs.TryGetValue(cue, out var first)) _ownerBuffs.Add(cue, buff);
                else if (buff.End > first.End)
                {
                    first.End = buff.End;
                    _ownerBuffs[cue] = first;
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
                Schedule(cue.WhileActive, GameplayCueEvent.WhileActive, BuffSource(slot, buff, pose),
                    seconds - origin.start, StepTime(buff.End) - origin.start, 0, false, origin.id);
            }
        }

        private void SamplePhase(int slot, in BattleHeroState state, double seconds)
        {
            var action = state.Action;
            var cue = PhaseCue(slot, action);
            if (cue == null) return;
            var pose = Actor(slot);
            if (action.Phase == AbilityPhase.Dashing)
                pose.rotation = Quaternion.LookRotation(BattleHeroPose.ToWorld(state.Direction));
            Sustain(cue, PhaseSource(slot, action, pose), seconds, StepTime(action.PhaseStartTime),
                StepTime(action.PhaseStartTime + action.PhaseDuration), (ulong)action.Phase);
        }

        // WhileActive 描述宿主仍存在时的动作集合。状态型动作按宿主复用，视觉按绝对时间重采样。
        private void Sustain(GameplayCueConfig cue, in GameplayCueParameters source, double seconds, double start, double end,
            ulong stage = 0)
        {
            Schedule(cue.WhileActive, GameplayCueEvent.WhileActive, source, seconds - start, end - start, stage, false);
        }

        private Transform Socket(int slot, string path)
        {
            var root = _heroes.HeroRoot(slot);
            if (string.IsNullOrEmpty(path)) return root;
            if (_sockets.TryGetValue((slot, path), out var socket)) return socket;
            socket = root.Find(path);
            if (socket == null)
                foreach (var child in root.GetComponentsInChildren<Transform>(true))
                    if (child.name == path) { socket = child; break; }
            if (socket == null) Debug.LogWarning($"Missing effect socket {path} on {root.name}.");
            return _sockets[(slot, path)] = socket != null ? socket : root;
        }

        // 每种 Prefab 只保留同时可见的峰值数量。复用时按绝对时间重新采样，不依赖上一个宿主。
        private sealed class Pool
        {
            private readonly List<View> _views = new();
            private int _used;

            internal View Take(GameObject prefab, Transform root)
            {
                if (_used == _views.Count) _views.Add(new View(Object.Instantiate(prefab, root)));
                return _views[_used++];
            }

            internal void Finish()
            {
                for (int i = _used; i < _views.Count; ++i) _views[i].Hide();
                _used = 0;
            }
        }

        private sealed class View
        {
            private readonly Transform _root;
            private readonly Vector3 _baseScale;
            private readonly ParticleSystem[] _particles;

            internal View(GameObject instance)
            {
                _root = instance.transform;
                _baseScale = _root.localScale;
                _particles = instance.GetComponentsInChildren<ParticleSystem>(true);
                foreach (var particle in _particles)
                {
                    var main = particle.main;
                    main.stopAction = ParticleSystemStopAction.None;
                    particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    if (particle.useAutoRandomSeed) particle.randomSeed = 1;
                }
            }

            internal void Sample(Vector3 position, Quaternion rotation, Vector3 scale, float time)
            {
                _root.SetPositionAndRotation(position, rotation);
                _root.localScale = Vector3.Scale(_baseScale, scale);
                if (!_root.gameObject.activeSelf) _root.gameObject.SetActive(true);
                foreach (var particle in _particles)
                    particle.Simulate(time, false, true, false);
            }

            internal void Hide()
            {
                if (_root.gameObject.activeSelf) _root.gameObject.SetActive(false);
            }
        }
    }
}
