using System;
using Moba.Battle;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Moba.Client
{
    /// <summary>仅回放创建。按播放时刻直接采样快照中的最近两段动画。</summary>
    internal sealed class BattleAnimationTimeline : IDisposable
    {
        private const double BlendSeconds = 0.2;
        private readonly Track[] _tracks;
        private PlayableGraph _graph;
        private int _lastStep = -1;
        private float _lastAlpha;

        internal BattleAnimationTimeline(BattleHeroView[] views)
        {
            _tracks = new Track[views.Length];
            _graph = PlayableGraph.Create("Battle replay");
            try
            {
                _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                for (int i = 0; i < views.Length; ++i)
                    _tracks[i] = new Track(_graph, views[i].Model);
                _graph.Play();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Sample(int step, in BattlePresentationFrame frame)
        {
            float alpha = frame.RenderAlpha;
            if (step == _lastStep && alpha == _lastAlpha) return;

            double seconds = (step + (double)alpha) / BattleInstance.FrameRate;
            // 整步取当前快照，进入下一段后取描述该路段的帧末状态。
            var heroes = alpha > 0 ? frame.NextHeroes : frame.Heroes;
            for (int i = 0; i < _tracks.Length; ++i)
                _tracks[i].Sample(heroes[i].CurrentAnimation, heroes[i].PreviousAnimation, seconds);
            _graph.Evaluate(0);
            _lastStep = step;
            _lastAlpha = alpha;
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
                // 只接管本局回放的模型实例，避免自动状态机在拖动后再次写入骨骼。
                model.runtimeAnimatorController = null;
                _idle = AnimationClipPlayable.Create(graph, idle);
                _run = AnimationClipPlayable.Create(graph, run);
                _mixer = AnimationMixerPlayable.Create(graph, 2);
                graph.Connect(_idle, 0, _mixer, 0);
                graph.Connect(_run, 0, _mixer, 1);
                var output = AnimationPlayableOutput.Create(graph, model.name, model);
                output.SetSourcePlayable(_mixer);
            }

            private static AnimationClip FindClip(AnimationClip[] clips, string suffix)
            {
                foreach (var clip in clips)
                    if (clip.name.EndsWith(suffix, StringComparison.Ordinal)) return clip;
                throw new InvalidOperationException($"Missing replay animation {suffix}.");
            }

            internal void Sample(in BattleAnimationState current, in BattleAnimationState previous, double seconds)
            {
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
