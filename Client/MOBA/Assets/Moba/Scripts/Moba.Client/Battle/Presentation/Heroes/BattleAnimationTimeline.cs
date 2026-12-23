using System;
using Moba.Battle;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Moba.Client
{
    /// <summary>仅回放创建。动作类型复用战斗快照，每步每个席位只缓存动作内的秒数。</summary>
    internal sealed class BattleAnimationTimeline : IDisposable
    {
        private readonly float[] _seconds;
        private readonly Track[] _tracks;
        private PlayableGraph _graph;
        private int _lastStep = -1;
        private float _lastAlpha;

        internal BattleAnimationTimeline(BattleReplayFile file, BattleHeroView[] views)
        {
            _seconds = BuildTimes(file);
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

        private static float[] BuildTimes(BattleReplayFile file)
        {
            int count = file.Init.Heroes.Count;
            var seconds = new float[(file.Count + 1) * count];
            var elapsed = new double[count];
            var baseSpeed = new double[count];
            for (int i = 0; i < count; ++i)
                baseSpeed[i] = file.Init.Heroes[i].Attributes.MoveSpeed.ToDouble();

            var previous = file.Seek(0).Heroes;
            for (int step = 1; step <= file.Count; ++step)
            {
                var current = file.Seek(step).Heroes;
                for (int i = 0; i < count; ++i)
                {
                    ref readonly var from = ref previous[i];
                    ref readonly var to = ref current[i];
                    if (from.IsMoving != to.IsMoving) elapsed[i] = 0;
                    // 跑步按本段实际路程推进。基础移速下跑一个周期的距离为基础移速 × 片段时长。
                    elapsed[i] += to.IsMoving
                        ? (to.Position - from.Position).Length.ToDouble() / baseSpeed[i]
                        : 1.0 / BattleInstance.FrameRate;
                    seconds[step * count + i] = (float)elapsed[i];
                }
                previous = current;
            }
            return seconds;
        }

        internal void Sample(int step, in BattlePresentationFrame frame)
        {
            float alpha = frame.RenderAlpha;
            if (step == _lastStep && alpha == _lastAlpha) return;

            int offset = step * _tracks.Length;
            for (int i = 0; i < _tracks.Length; ++i)
            {
                bool running = frame.Heroes[i].IsMoving;
                float time = _seconds[offset + i];
                if (alpha > 0)
                {
                    // 下一步的移动结果描述两帧之间的路段。切换动作时从新片段的零点插值。
                    bool nextRunning = frame.NextHeroes[i].IsMoving;
                    time = Mathf.Lerp(running == nextRunning ? time : 0, _seconds[offset + _tracks.Length + i], alpha);
                    running = nextRunning;
                }
                _tracks[i].Sample(running, time);
            }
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

            internal void Sample(bool running, float time)
            {
                _mixer.SetInputWeight(0, running ? 0 : 1);
                _mixer.SetInputWeight(1, running ? 1 : 0);
                if (running) _run.SetTime(time % _runLength);
                else _idle.SetTime(time % _idleLength);
            }
        }
    }
}
