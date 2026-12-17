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
        private readonly BattleRenderTimeScaleController _renderTimeScaleController = new BattleRenderTimeScaleController();
        private double _renderFrame;
        private ulong _lastSampleFrameID;
        private double _sampleElapsedSeconds;

        public long BattleStartTimeUs { get; private set; }
        public bool IsInitialized => _clock != null;
        public bool HasServerTime { get; private set; }
        public double EstimatedServerFrame { get; private set; }

        /// <summary>本人预测目标。仅在校时有效且已有权威基准时可用，不代表已模拟到此帧。</summary>
        public bool IsPredictionReady { get; private set; }
        public double PredictionLeadFrames { get; private set; }
        public ulong PredictionFrameID => (ulong)_predictionFrame;
        public double PredictionAlpha => _predictionFrame - PredictionFrameID;

        /// <summary>建议在下一预测步执行输入。提前量已含上行缓冲，时间基准未就绪时交给服务器按收包时刻调度。</summary>
        public ulong InputTargetFrameID => IsPredictionReady ? PredictionFrameID + 1 : 0;

        /// <summary>首份全量即可定位，至少有一帧连续余量后开始播放。</summary>
        public bool IsRenderReady { get; private set; }
        public ulong RenderFrameID => (ulong)_renderFrame;
        public double RenderAlpha => _renderFrame - RenderFrameID;

        /// <summary>最新已应用帧与播放位置的实际距离。余量为零时保持末端姿态，不外推。</summary>
        public double RenderBufferedFrames => _lastSampleFrameID - _renderFrame;

        /// <summary>最近一次调速使用的平滑余量，仅供观察，不参与播放边界判断。</summary>
        public double SmoothedBufferedFrames => _renderTimeScaleController.SmoothedBufferedFrames;

        /// <summary>下一段表现时间相对于本地单调时间的推进倍率。等待快照期间即使倍率非零，播放位置也不会前进。</summary>
        public double RenderTimeScale => _renderTimeScaleController.TimeScale;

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
            if (latest != 0)
            {
                AdvanceRender(elapsedSeconds, sync.OldestServerFrameID, latest);
            }
        }

        private void AdvanceRender(double elapsedSeconds, ulong oldest, ulong latest)
        {
            // 此处余量对应上一次渲染结束时的状态。只有一份全量或已播到末端时，等新的权威帧。
            if (RenderBufferedFrames == 0 && latest == _lastSampleFrameID)
            {
                return;
            }

            if (!IsRenderReady || _renderFrame < oldest)
            {
                // 首批快照、跨缺口全量或播放端点已被覆盖。只有一帧时先显示静态姿态。
                IsRenderReady = latest - oldest >= RenderBufferFrames;
                _renderFrame = IsRenderReady ? latest - RenderBufferFrames : latest;
                ResetRenderSampling(latest);
                return;
            }

            if (RenderBufferedFrames == 0)
            {
                // 余量耗尽后，保留原播放位置，用新到的全部余量恢复。等待时间不用于追帧或滤波。
                ResetRenderSampling(latest);
                return;
            }

            // 每个渲染帧按上一次选定的倍率前进。实际权威端点是硬上限，滤波结果不能放宽它。
            _renderFrame = Math.Min(latest, _renderFrame + elapsedSeconds * BattleInstance.FrameRate * RenderTimeScale);
            _sampleElapsedSeconds += elapsedSeconds;
            if (latest == _lastSampleFrameID)
            {
                return;
            }

            // 两份快照之间余量自然下降。只在最新帧变化时采一次推进后的余量，
            // 避免高帧率重复采到低谷，也避免一次批量应用产生多个零间隔样本。
            _lastSampleFrameID = latest;
            _renderTimeScaleController.Sample(RenderBufferedFrames, RenderBufferFrames, _sampleElapsedSeconds);
            _sampleElapsedSeconds = 0;
        }

        private void ResetRenderSampling(ulong latest)
        {
            _lastSampleFrameID = latest;
            _sampleElapsedSeconds = 0;
            _renderTimeScaleController.Reset(RenderBufferedFrames);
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
            ResetRenderSampling(0);
        }
    }
}
