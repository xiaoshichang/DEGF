using System;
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

        internal BattleAnimationSampler(BattleHeroView[] views)
        {
            _tracks = new Track[views.Length];
            _graph = PlayableGraph.Create("Battle heroes");
            try
            {
                _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                for (int i = 0; i < views.Length; ++i)
                    _tracks[i] = new Track(_graph, views[i].Model);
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

        internal void Sample(in BattlePresentationFrame frame, int predictedSlot)
        {
            // 暂停和权威播放耗尽时保留姿势。预测即使在相同时刻也可能因校正而变化。
            if (predictedSlot < 0 && frame.RenderSeconds == _lastAuthoritativeSeconds) return;
            for (int i = 0; i < _tracks.Length; ++i)
            {
                if (i == predictedSlot)
                    _tracks[i].Sample(frame.PredictedPrevious, frame.PredictedCurrent, frame.LocalAlpha, frame.PredictedSeconds);
                else
                    _tracks[i].Sample(frame.Heroes[i], frame.NextHeroes[i], frame.RenderAlpha, frame.RenderSeconds);
            }
            _graph.Evaluate(0);
            _lastAuthoritativeSeconds = predictedSlot < 0 ? frame.RenderSeconds : -1;
        }

        public void Dispose()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }

        private readonly struct Track
        {
            private readonly AnimationMixerPlayable _mixer;
            private readonly AnimationClipPlayable _idle;
            private readonly AnimationClipPlayable _run;
            private readonly float _idleLength;
            private readonly float _runLength;

            internal Track(PlayableGraph graph, Animator model)
            {
                var clips = model.runtimeAnimatorController.animationClips;
                var idle = FindClip(clips, "_Idle");
                var run = FindClip(clips, "_Run");
                _idleLength = idle.length;
                _runLength = run.length;
                // 只接管本局模型实例，避免自动状态机再次写入骨骼。
                model.runtimeAnimatorController = null;
                _idle = AnimationClipPlayable.Create(graph, idle);
                _run = AnimationClipPlayable.Create(graph, run);
                _mixer = AnimationMixerPlayable.Create(graph, 2);
                graph.Connect(_idle, 0, _mixer, 0);
                graph.Connect(_run, 0, _mixer, 1);
                _mixer.SetInputWeight(0, 1f);
                var output = AnimationPlayableOutput.Create(graph, model.name, model);
                output.SetSourcePlayable(_mixer);
            }

            private static AnimationClip FindClip(AnimationClip[] clips, string suffix)
            {
                foreach (var clip in clips)
                    if (clip.name.EndsWith(suffix, StringComparison.Ordinal)) return clip;
                throw new InvalidOperationException($"Missing battle animation {suffix}.");
            }

            internal void Sample(in BattleHeroState from, in BattleHeroState to, float alpha, double seconds)
            {
                // 整步取左端点。进入下一段后，右端点描述该段的动画及其进入时间。
                ref readonly var hero = ref (alpha > 0 ? ref to : ref from);
                var current = hero.CurrentAnimation;
                var previous = hero.PreviousAnimation;
                double elapsed = seconds - current.StartTime.ToDouble();
                float weight = previous.Sequence == 0 ? 1f : Mathf.Clamp01((float)(elapsed / BlendSeconds));
                float runWeight = current.Type == BattleAnimationType.Run ? weight : 1f - weight;
                _mixer.SetInputWeight(0, 1f - runWeight);
                _mixer.SetInputWeight(1, runWeight);
                SampleClip(current.Type, elapsed);
                if (weight < 1f) SampleClip(previous.Type, seconds - previous.StartTime.ToDouble());
            }

            private void SampleClip(BattleAnimationType type, double time)
            {
                if (type == BattleAnimationType.Run) _run.SetTime(time % _runLength);
                else _idle.SetTime(time % _idleLength);
            }
        }
    }
}
