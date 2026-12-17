using System;
using Assets.Scripts.DE.Client.Network;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>单局时间坐标。帧位置的整数部分表示已过的帧边界，小数部分表示距下一帧的进度。</summary>
    public sealed class ClientBattleTimeline
    {
        private const int InputBufferFrames = 1;
        private const int RenderBufferFrames = 1;
        private const int MicrosecondsPerSecond = 1_000_000;
        private NetworkClock _clock;
        private double _predictionFrame;
        private double _renderFrame;

        public long BattleStartTimeUs { get; private set; }
        public bool IsInitialized => _clock != null;
        public bool HasServerTime { get; private set; }
        public double EstimatedServerFrame { get; private set; }

        /// <summary>本人预测目标。仅在校时有效且已有权威基准时可用，不代表已模拟到此帧。</summary>
        public bool IsPredictionReady { get; private set; }
        public double PredictionLeadFrames { get; private set; }
        public ulong PredictionFrameID => (ulong)_predictionFrame;
        public double PredictionAlpha => _predictionFrame - PredictionFrameID;

        /// <summary>首份全量即可定位，至少有一帧连续余量后开始播放。</summary>
        public bool IsRenderReady { get; private set; }
        public ulong RenderFrameID => (ulong)_renderFrame;
        public double RenderAlpha => _renderFrame - RenderFrameID;
        public double RenderBufferedFrames { get; private set; }

        internal void Init(long battleStartTimeUs, NetworkClock clock)
        {
            BattleStartTimeUs = battleStartTimeUs;
            _clock = clock;
            UpdateTargets(0);
        }

        // 按整秒和秒内余数校验理论帧末时间，避免外部帧号乘微秒时溢出。
        internal bool MatchesFrameTime(ulong frameID, long serverTimeUs)
        {
            long elapsed = serverTimeUs - BattleStartTimeUs;
            return elapsed >= 0
                && (ulong)(elapsed / MicrosecondsPerSecond) == frameID / BattleInstance.FrameRate
                && (ulong)(elapsed % MicrosecondsPerSecond) ==
                    frameID % BattleInstance.FrameRate * MicrosecondsPerSecond / BattleInstance.FrameRate;
        }

        private void UpdateTargets(ulong latest)
        {
            HasServerTime = _clock.IsSynchronized;
            IsPredictionReady = HasServerTime && latest != 0;
            if (!HasServerTime)
            {
                EstimatedServerFrame = 0;
                PredictionLeadFrames = 0;
                _predictionFrame = 0;
                return;
            }

            long elapsed = _clock.EstimatedServerTime - BattleStartTimeUs;
            // 已应用帧是进度下限，校时误差不能把预测基准推回它之前。
            EstimatedServerFrame = Math.Max(latest, elapsed * (double)BattleInstance.FrameRate / MicrosecondsPerSecond);
            if (IsPredictionReady)
            {
                PredictionLeadFrames = InputBufferFrames
                    + _clock.RoundTripTime * 0.5 * BattleInstance.FrameRate / MicrosecondsPerSecond;
                _predictionFrame = EstimatedServerFrame + PredictionLeadFrames;
            }
        }

        /// <summary>每个渲染帧在本轮快照提交后推进一次。只使用已应用的连续历史，不读取收包队列。</summary>
        internal void Advance(double elapsedSeconds, ClientBattleFrameStateSync sync)
        {
            if (!IsInitialized)
            {
                return;
            }

            ulong latest = sync.LastAppliedServerFrameID;
            UpdateTargets(latest);
            if (latest == 0)
            {
                return;
            }

            ulong oldest = sync.OldestServerFrameID;
            if (!IsRenderReady || _renderFrame < oldest)
            {
                // 首批快照或历史跨过播放位置时重新定位。单份全量只显示静态姿态。
                IsRenderReady = latest - oldest >= RenderBufferFrames;
                _renderFrame = IsRenderReady ? latest - RenderBufferFrames : latest;
            }
            else
            {
                _renderFrame = Math.Min(latest, _renderFrame + elapsedSeconds * BattleInstance.FrameRate);
            }
            RenderBufferedFrames = latest - _renderFrame;
        }

        internal void UnInit()
        {
            _clock = null;
            BattleStartTimeUs = 0;
            HasServerTime = false;
            EstimatedServerFrame = 0;
            IsPredictionReady = false;
            PredictionLeadFrames = 0;
            _predictionFrame = 0;
            IsRenderReady = false;
            _renderFrame = 0;
            RenderBufferedFrames = 0;
        }
    }
}
