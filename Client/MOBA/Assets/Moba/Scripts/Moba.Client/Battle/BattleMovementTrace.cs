#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Text;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>按局记录重放与校正。仅在录制时保留最近的渲染帧，停止时一次性导出，不在推进过程中写文件。</summary>
    internal sealed class BattleMovementTrace
    {
        private const int Capacity = 8192;
        private Sample[] _samples;
        private int _next;
        private int _count;
        private double _startTime;
        private float _correction;
        private int _replay;
        private bool _rebased;

        internal bool Recording => _samples != null;
        internal int LastReplay { get; private set; }
        internal int Corrections { get; private set; }
        internal float LastDistance { get; private set; }
        internal float PeakDistance { get; private set; }

        // 帧历史槽会复用。只保留英雄值快照，其路径数组创建后只读。
        private struct Sample
        {
            internal double Time, Render, Available, Smoothed, Target, Scale, Wait, Extra, Lead;
            internal ulong Applied, Received, Sim, Predict;
            internal uint Sent, Ack;
            internal int Underruns, Replay;
            internal bool Predicting, Smooth, Rebased;
            internal float Correction;
            internal BattleHeroState Authority, Prediction;
            internal Vector3 Display;
        }

        internal void BeginUpdate()
        {
            _correction = 0;
            _replay = 0;
            _rebased = false;
        }

        internal void RecordReplay(int frames) => LastReplay = _replay = frames;

        internal void RecordRebase()
        {
            LastReplay = 0;
            _rebased = true;
        }

        // 只比较同一插值时刻的重放前后位置，不把预测领先的正常位移计为误差。
        internal void RecordCorrection(float distance)
        {
            if (distance > 0)
            {
                ++Corrections;
                _correction = LastDistance = distance;
                PeakDistance = Mathf.Max(PeakDistance, distance);
            }
        }

        internal string Start()
        {
            if (Recording)
            {
                return "Movement trace already recording.";
            }
            _samples = new Sample[Capacity];
            _next = _count = 0;
            _startTime = Time.realtimeSinceStartupAsDouble;
            return "Recording movement. Use battle.debug.trace off to export before leaving.";
        }

        internal void Capture(ClientBattle battle, int slot, Vector3 display)
        {
            var sync = battle.FrameStateSync;
            if (!sync.TryGetFrame(sync.LastAppliedServerFrameID, out var latest))
            {
                return;
            }
            var timeline = battle.Timeline;
            var prediction = battle.Prediction;
            _samples[_next] = new Sample
            {
                Time = Time.realtimeSinceStartupAsDouble - _startTime,
                Applied = latest.ServerFrameID,
                Received = sync.LastReceivedServerFrameID,
                Sent = battle.Input.LastSentCommandSeq,
                Ack = latest.LastProcessedCommandSeq,
                Predicting = prediction.IsActive,
                Predict = timeline.PredictionFrameID,
                Sim = battle.CurrentFrameID,
                Render = timeline.RenderFrameID + timeline.RenderAlpha,
                Available = timeline.RenderBufferedFrames,
                Smoothed = timeline.SmoothedBufferedFrames,
                Target = timeline.TargetRenderBufferFrames,
                Extra = timeline.TargetInputBufferFrames,
                Lead = timeline.PredictionLeadFrames,
                Scale = timeline.RenderTimeScale,
                Underruns = battle.NetworkStats.RenderUnderrunCount,
                Wait = battle.NetworkStats.RenderUnderrunSeconds,
                Smooth = battle.Presentation.Correction.Enabled,
                Replay = _replay,
                Rebased = _rebased,
                Correction = _correction,
                Authority = latest.Heroes[slot],
                Prediction = prediction.CurrentState,
                Display = display
            };
            _next = (_next + 1) % Capacity;
            _count = Math.Min(_count + 1, Capacity);
        }

        internal string Export(Guid battleId)
        {
            if (!Recording)
            {
                return "Movement trace is off.";
            }
            string path = Path.Combine(Application.persistentDataPath, $"movement-{battleId:N}-{Guid.NewGuid():N}.csv");
            try
            {
                using (var writer = new StreamWriter(path, false, Encoding.UTF8))
                {
                    writer.WriteLine("seconds,received,applied,sent,ack,predict,sim,extra,lead,render,available,ema,target,scale,underruns,waitSeconds,"
                        + "smooth,replayFrames,rebased,correctionM,authX,authZ,authPathID,authNext,authBlocked,authRemaining,"
                        + "simX,simZ,simPathID,simNext,simBlocked,simRemaining,displayX,displayZ");
                    for (int i = 0; i < _count; ++i)
                    {
                        ref readonly var s = ref _samples[(_next + Capacity - _count + i) % Capacity];
                        writer.Write(FormattableString.Invariant($"{s.Time:F6},{s.Received},{s.Applied},{s.Sent},{s.Ack},"));
                        writer.Write(s.Predicting ? FormattableString.Invariant($"{s.Predict},{s.Sim},{s.Extra:F4},{s.Lead:F4},") : ",,,,");
                        writer.Write(FormattableString.Invariant($"{s.Render:F4},{s.Available:F4},{s.Smoothed:F4},{s.Target:F4},"));
                        writer.Write(FormattableString.Invariant($"{s.Scale:F4},{s.Underruns},{s.Wait:F6},"));
                        writer.Write(FormattableString.Invariant($"{s.Smooth},{s.Replay},{s.Rebased},{s.Correction:F6},"));
                        WriteState(writer, s.Authority);
                        if (s.Predicting)
                        {
                            WriteState(writer, s.Prediction);
                        }
                        else
                        {
                            writer.Write(",,,,,,");
                        }
                        writer.WriteLine(FormattableString.Invariant($"{s.Display.x:F6},{s.Display.z:F6}"));
                    }
                }
                _samples = null;
                return $"Saved {_count} movement samples to {path}";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return $"Trace export failed. Recording continues. {ex.Message}";
            }
        }

        private static void WriteState(TextWriter writer, in BattleHeroState state)
        {
            var p = BattleHeroPose.ToWorld(state.Position);
            var move = state.Movement;
            writer.Write(FormattableString.Invariant($"{p.x:F6},{p.z:F6},{move.PathID},{move.NextCorner},{move.IsBlocked},"));
            foreach (var corner in move.RemainingPath)
            {
                var point = BattleHeroPose.ToWorld(corner);
                writer.Write(FormattableString.Invariant($"{point.x:F4}/{point.z:F4} "));
            }
            writer.Write(',');
        }

        internal void Clear()
        {
            _samples = null;
            LastReplay = Corrections = 0;
            LastDistance = PeakDistance = 0;
        }
    }
}
#endif
