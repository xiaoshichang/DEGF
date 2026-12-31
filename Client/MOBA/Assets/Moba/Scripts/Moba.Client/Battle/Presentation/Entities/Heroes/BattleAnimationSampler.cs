using System;
using System.Collections.Generic;
using FixedNumerics;
using Moba.Battle;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Moba.Client
{
    /// <summary>联机和回放共用每局一张手动播放图。每个席位按显示姿态的时间采样最近两段动画。</summary>
    internal sealed class BattleAnimationSampler : IDisposable
    {
        private const double BlendSeconds = 0.2;
        private readonly Track[] _tracks;
        private PlayableGraph _graph;
        private double _lastAuthoritativeSeconds = -1;

        internal BattleAnimationSampler(BattlePresentationHeroView[] heroes)
        {
            _tracks = new Track[heroes.Length];
            _graph = PlayableGraph.Create("Battle heroes");
            try
            {
                _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                for (int i = 0; i < heroes.Length; ++i)
                {
                    _tracks[i] = new Track(_graph, heroes[i].Animator, heroes[i].Definition);
                }
                _graph.Play();
                // 首份联机快照到达前先显示待机姿势。
                _graph.Evaluate(0);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Sample(in BattlePresentationFrame frame, int predictedSlot,
            Dictionary<int, (AnimationClip clip, float time)> cues)
        {
            // 暂停和权威播放耗尽时保留姿势。预测即使在相同时刻也可能因校正而变化。
            bool authoritative = cues.Count == 0 && predictedSlot < 0 && !frame.AttackWindup.HasValue;
            if (authoritative && frame.RenderSeconds == _lastAuthoritativeSeconds)
            {
                return;
            }
            for (int i = 0; i < _tracks.Length; ++i)
            {
                if (cues.TryGetValue(i, out var cue) &&
                    (frame.RenderAlpha >= 1 ? frame.NextHeroes[i].LifeState : frame.Heroes[i].LifeState) == BattleLifeState.Alive)
                {
                    _tracks[i].SampleCue(_graph, cue.clip, cue.time);
                    continue;
                }
                _tracks[i].ResetCue();
                if (i == frame.PredictedSlot && frame.AttackWindup is double windup)
                {
                    _tracks[i].SampleWindup(windup);
                }
                else if (i == predictedSlot)
                {
                    _tracks[i].Sample(frame.PredictedPrevious, frame.PredictedCurrent, frame.LocalAlpha, frame.PredictedSeconds);
                }
                else
                {
                    _tracks[i].Sample(frame.Heroes[i], frame.NextHeroes[i], frame.RenderAlpha, frame.RenderSeconds);
                }
            }
            _graph.Evaluate(0);
            _lastAuthoritativeSeconds = authoritative ? frame.RenderSeconds : -1;
        }

        public void Dispose()
        {
            if (_graph.IsValid())
            {
                _graph.Destroy();
            }
        }

        private sealed class Track
        {
            private readonly AnimationMixerPlayable _mixer;
            private AnimationClip _cueClip;
            private AnimationClipPlayable _cuePlayable;
            private readonly AnimationClipPlayable _idle;
            private readonly AnimationClipPlayable _run;
            private readonly AnimationClipPlayable _death;
            private readonly AnimationClipPlayable _attack;
            private readonly float _attackLength;
            private readonly double _releasePoint;
            private readonly FixedPoint _windup;
            private readonly HeroDefinition _definition;
            private readonly float _deathLength;
            private readonly float _idleLength;
            private readonly float _runLength;

            internal Track(PlayableGraph graph, Animator model, HeroDefinition definition)
            {
                var clips = model.runtimeAnimatorController.animationClips;
                var idle = FindClip(clips, "_Idle");
                var run = FindClip(clips, "_Run");
                var death = FindClip(clips, "_Death");
                var attack = FindClip(clips, "_Attack");
                // 现有片段无动画事件。按弓手松弦、其余模型挥击伸展的位置分段采样。
                _releasePoint = attack.name == "Archer_Attack" ? 0.5 : 0.75;
                _attackLength = attack.length;
                _definition = definition;
                _windup = definition.Attributes.AttackWindupSeconds;
                _deathLength = death.length;
                _idleLength = idle.length;
                _runLength = run.length;
                // 只接管本局模型实例，避免自动状态机再次写入骨骼。
                model.runtimeAnimatorController = null;
                _idle = AnimationClipPlayable.Create(graph, idle);
                _run = AnimationClipPlayable.Create(graph, run);
                _death = AnimationClipPlayable.Create(graph, death);
                _attack = AnimationClipPlayable.Create(graph, attack);
                _mixer = AnimationMixerPlayable.Create(graph, 5);
                graph.Connect(_attack, 0, _mixer, (int)BattleAnimationType.Attack);
                graph.Connect(_death, 0, _mixer, 2);
                graph.Connect(_idle, 0, _mixer, 0);
                graph.Connect(_run, 0, _mixer, 1);
                _mixer.SetInputWeight(0, 1f);
                var output = AnimationPlayableOutput.Create(graph, model.name, model);
                output.SetSourcePlayable(_mixer);
            }

            // 第五路由 Cue 临时接管，结束时按当前战斗时间直接恢复基础姿势。
            internal void SampleCue(PlayableGraph graph, AnimationClip clip, float seconds)
            {
                if (_cueClip != clip)
                {
                    if (_cueClip != null)
                    {
                        graph.Disconnect(_mixer, 4);
                        graph.DestroyPlayable(_cuePlayable);
                    }
                    _cueClip = clip;
                    _cuePlayable = AnimationClipPlayable.Create(graph, clip);
                    graph.Connect(_cuePlayable, 0, _mixer, 4);
                }
                for (int i = 0; i < 4; ++i)
                {
                    _mixer.SetInputWeight(i, 0);
                }
                _mixer.SetInputWeight(4, 1);
                _cuePlayable.SetTime(seconds);
            }

            internal void ResetCue()
            {
                if (_cueClip != null)
                {
                    _mixer.SetInputWeight(4, 0);
                }
            }

            private static AnimationClip FindClip(AnimationClip[] clips, string suffix)
            {
                foreach (var clip in clips)
                {
                    if (clip.name.EndsWith(suffix, StringComparison.Ordinal))
                    {
                        return clip;
                    }
                }
                throw new InvalidOperationException($"Missing battle animation {suffix}.");
            }

            internal void SampleWindup(double progress)
            {
                for (int i = 0; i < 4; ++i)
                {
                    _mixer.SetInputWeight(i, i == (int)BattleAnimationType.Attack ? 1f : 0f);
                }
                _attack.SetTime(_attackLength * _releasePoint * progress);
            }

            internal void Sample(in BattleHeroState from, in BattleHeroState to, float alpha, double seconds)
            {
                // 整步取左端点。进入下一段后，右端点描述该段的动画及其进入时间。
                bool movingInterval = from.LifeState == BattleLifeState.Alive && to.LifeState == BattleLifeState.Alive;
                bool attack = from.CurrentAnimation.Type == BattleAnimationType.Attack || to.CurrentAnimation.Type == BattleAnimationType.Attack;
                bool next = movingInterval && !attack ? alpha > 0 : alpha >= 1;
                ref readonly var hero = ref (next ? ref to : ref from);
                var current = hero.CurrentAnimation;
                var previous = hero.PreviousAnimation;
                double elapsed = Math.Max(0, seconds - current.StartTime.ToDouble());
                bool snap = previous.Sequence == 0 || current.Type == previous.Type ||
                    previous.Type == BattleAnimationType.Death || current.Type == BattleAnimationType.Death;
                double blend = current.Type == BattleAnimationType.Attack || previous.Type == BattleAnimationType.Attack ? 0.06 : BlendSeconds;
                float weight = snap ? 1f : Mathf.Clamp01((float)(elapsed / blend));
                for (int i = 0; i < 4; i++)
                {
                    _mixer.SetInputWeight(i, i == (int)current.Type ? weight : i == (int)previous.Type ? 1f - weight : 0f);
                }
                SampleClip(current, seconds, hero.Action);
                if (weight < 1f)
                {
                    SampleClip(previous, seconds);
                }
            }

            private void SampleClip(BattleAnimationState state, double seconds, BattleActionState action = default)
            {
                var type = state.Type;
                double time = Math.Max(0, seconds - state.StartTime.ToDouble());
                if (type == BattleAnimationType.Attack)
                {
                    var ability = action.AbilityId == 0 ? _definition.BasicAttack : _definition.Resolve(action.Slot, action.AbilityId);
                    var windup = action.Slot == AbilitySlot.BasicAttack ? _windup : ability.CastPointSeconds;
                    var recovery = ability.RecoverySeconds;
                    // 引导和跨帧等待期间保持出手姿势，从实际进入后摇的时刻开始收招。
                    double progress = action.Phase is AbilityPhase.Channeling or AbilityPhase.Executing ? _releasePoint
                        : action.Phase == AbilityPhase.Recovery && (ability.Graph.HasChannel || ability.Graph.HasWait)
                            ? BattleAttackSampling.ClipProgress(action.PhaseStartTime, 0, recovery, seconds, _releasePoint)
                            : BattleAttackSampling.ClipProgress(state.StartTime, windup, recovery, seconds, _releasePoint);
                    _attack.SetTime(_attackLength * progress);
                }
                else if (type == BattleAnimationType.Death)
                {
                    _death.SetTime(Math.Min(time, _deathLength));
                }
                else if (type == BattleAnimationType.Run)
                {
                    _run.SetTime(time % _runLength);
                }
                else
                {
                    _idle.SetTime(time % _idleLength);
                }
            }
        }
    }
}
