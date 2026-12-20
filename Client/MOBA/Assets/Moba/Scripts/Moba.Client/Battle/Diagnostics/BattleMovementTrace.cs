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
            internal float Correction, FrameMs;
            internal BattleHeroState Authority, Prediction;
            internal Vector2 Stick;
            internal Vector3 Display, Forward, Camera, Focus;
            internal float? LogicSpeed;
            internal bool Sliding;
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

        internal void Capture(ClientBattle battle, Camera camera)
        {
            var views = battle.Presentation.Heroes;
            var sync = battle.FrameStateSync;
            if (!sync.TryGetFrame(sync.LastAppliedServerFrameID, out var latest))
            {
                return;
            }
            var timeline = battle.Timeline;
            var prediction = battle.Prediction;
            int slot = views.LocalSlot;
            ref var sample = ref _samples[_next];
            sample = new Sample
            {
                Time = Time.realtimeSinceStartupAsDouble - _startTime,
                FrameMs = Time.unscaledDeltaTime * 1000,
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
                Smooth = views.SmoothingEnabled,
                Replay = _replay,
                Rebased = _rebased,
                Correction = _correction,
                Authority = latest.Heroes[slot],
                Prediction = prediction.CurrentState,
                Stick = battle.Input.StickDirection,
                Display = views.LocalPosition,
                Forward = views.LocalForward,
                Camera = camera.transform.position,
                Focus = battle.Presentation.Camera.CameraFocus
            };
            // 刚恢复到权威基准时，预测插值的两个端点相同，实际步长应从相邻权威帧读取。
            if (prediction.IsActive && battle.CurrentFrameID > latest.ServerFrameID)
            {
                MeasureStep(ref sample, prediction.PreviousState, prediction.CurrentState);
            }
            else if (sync.TryGetFrame(latest.ServerFrameID - 1, out var previous))
            {
                MeasureStep(ref sample, previous.Heroes[slot], latest.Heroes[slot]);
            }
            _next = (_next + 1) % Capacity;
            _count = Math.Min(_count + 1, Capacity);
        }

        // 用同一时间轴相邻两帧的实际位移，排除渲染插值和网络校正。横向偏差容许两个定点刻度的截断。
        private static void MeasureStep(ref Sample sample, in BattleHeroState from, in BattleHeroState to)
        {
            var delta = BattleHeroPose.ToWorld(to.Position - from.Position);
            sample.LogicSpeed = delta.magnitude * BattleInstance.FrameRate;
            var facing = BattleHeroPose.ToWorld(to.Direction);
            sample.Sliding = to.Movement.Mode == BattleMovementMode.Direction
                && Mathf.Abs(delta.x * facing.z - delta.z * facing.x) > 2f / BattleNavigationMap.Precision;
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
                        + "simX,simZ,simPathID,simNext,simBlocked,simRemaining,displayX,displayZ,"
                        + "frameMs,stickX,stickZ,logicDirX,logicDirZ,modelDirX,modelDirZ,logicMps,sliding,displayMps,"
                        + "focusX,focusZ,cameraX,cameraY,cameraZ");
                    for (int i = 0; i < _count; ++i)
                    {
                        int index = (_next + Capacity - _count + i) % Capacity;
                        ref readonly var s = ref _samples[index];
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
                        writer.Write(FormattableString.Invariant($"{s.Display.x:F6},{s.Display.z:F6},{s.FrameMs:F3},{s.Stick.x:F5},{s.Stick.y:F5},"));
                        var facing = BattleHeroPose.ToWorld(s.Predicting ? s.Prediction.Direction : s.Authority.Direction);
                        writer.Write(FormattableString.Invariant($"{facing.x:F5},{facing.z:F5},{s.Forward.x:F5},{s.Forward.z:F5},"));
                        writer.Write(s.LogicSpeed.HasValue ? FormattableString.Invariant($"{s.LogicSpeed:F4},{s.Sliding},") : ",,");
                        ref readonly var prev = ref _samples[(index + Capacity - 1) % Capacity];
                        if (i > 0 && s.Time > prev.Time)
                        {
                            double speed = Vector3.Distance(prev.Display, s.Display) / (s.Time - prev.Time);
                            writer.Write(FormattableString.Invariant($"{speed:F4}"));
                        }
                        writer.WriteLine(FormattableString.Invariant($",{s.Focus.x:F5},{s.Focus.z:F5},{s.Camera.x:F5},{s.Camera.y:F5},{s.Camera.z:F5}"));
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
