using System;
using Assets.Scripts.DE.Client.Network;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>单局时间坐标。帧位置的整数部分表示已过的帧边界，小数部分表示距下一帧的进度。</summary>
    public sealed class ClientBattleTimeline
    {
        private const double PauseSeconds = 1.0;
        private const double LeadIncreasePerSecond = 1.5;
        private const double LeadDecreasePerSecond = 0.75;
        private readonly BattleBufferSizeController _bufferSizing = new BattleBufferSizeController();
        private const int MicrosecondsPerSecond = 1_000_000;
        private NetworkClock _clock;
        private double _predictionFrame;
        private readonly BattleRenderTimeScaleController _renderTimeScaleController = new BattleRenderTimeScaleController();
        private double _renderFrame;
        private ulong _lastSampleFrameID;
        private double _sampleElapsedSeconds;
        private double _snapshotSilenceSeconds;

        public long BattleStartTimeUs { get; private set; }
        public bool IsInitialized => _clock != null;
        public bool HasServerTime { get; private set; }
        public double EstimatedServerFrame { get; private set; }
        internal ClientBattleNetworkStats NetworkStats { get; } = new ClientBattleNetworkStats();
        public bool AdaptiveBufferSizingEnabled => _bufferSizing.Enabled;

        /// <summary>上行目标缓冲大小，在半 RTT 基线之外额外预留的帧数。</summary>
        public double TargetInputBufferFrames => _bufferSizing.InputFrames;

        /// <summary>下行目标缓冲大小，相对最新已应用权威帧预留的播放帧数。</summary>
        public double TargetRenderBufferFrames => _bufferSizing.RenderFrames;

        /// <summary>本人预测目标。仅在校时有效且已有权威基准时可用，不代表已模拟到此帧。</summary>
        public bool IsPredictionReady { get; private set; }
        public double TargetPredictionLeadFrames { get; private set; }
        public double PredictionLeadFrames { get; private set; }
        internal ulong BaseInputTargetFrameID { get; private set; }
        public ulong PredictionFrameID => (ulong)_predictionFrame;
        public double PredictionAlpha => _predictionFrame - PredictionFrameID;

        /// <summary>建议在下一预测步执行输入。提前量已含上行缓冲，时间基准未就绪时交给服务器按收包时刻调度。</summary>
        public ulong InputTargetFrameID => IsPredictionReady ? PredictionFrameID + 1 : 0;

        /// <summary>首份全量即可定位，连续余量达到目标后开始播放。</summary>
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
            UpdateTargets(0, 0);
        }

        internal void SetAdaptiveBufferSizing(bool enabled)
        {
            if (_bufferSizing.Enabled != enabled)
            {
                _bufferSizing.Reset(enabled);
            }
        }

        // 在本轮确认出队之前划清统计边界。正常网络抖动仍采样，只有本地长暂停或校时切换才重建窗口。
        internal void BeginUpdate(double seconds, uint lastSentCommandSeq)
        {
            _snapshotSilenceSeconds += seconds;
            if (seconds >= PauseSeconds || HasServerTime != _clock.IsSynchronized)
            {
                NetworkStats.ResetWindows(lastSentCommandSeq, _clock.IsSynchronized ? _clock.EstimatedServerTime : 0);
                _bufferSizing.Reset(_bufferSizing.Enabled);
            }
        }

        internal void RecordSnapshot(long serverTimeUs, bool gap)
        {
            // 仅凭下行静默无法区分 Game 停帧和网络中断。恢复时跳过已积压的理论帧，不干扰输入窗口。
            bool resumed = _lastSampleFrameID != 0 && _snapshotSilenceSeconds >= PauseSeconds;
            _snapshotSilenceSeconds = 0;
            if (gap || resumed)
            {
                NetworkStats.ClearSnapshots(resumed && _clock.IsSynchronized ? _clock.EstimatedServerTime : 0);
                _bufferSizing.ResetRender();
            }
            if (_clock.IsSynchronized)
            {
                NetworkStats.RecordSnapshot(serverTimeUs, _clock.EstimatedServerTime);
            }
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

        private void UpdateTargets(ulong latest, double elapsedSeconds)
        {
            bool wasReady = IsPredictionReady;
            HasServerTime = _clock.IsSynchronized;
            IsPredictionReady = HasServerTime && latest != 0;
            if (!HasServerTime)
            {
                EstimatedServerFrame = 0;
                BaseInputTargetFrameID = 0;
                TargetPredictionLeadFrames = 0;
                PredictionLeadFrames = 0;
                _predictionFrame = 0;
                return;
            }

            long elapsed = _clock.EstimatedServerTime - BattleStartTimeUs;
            // 已应用帧是进度下限，校时误差不能把预测基准推回它之前。
            EstimatedServerFrame = Math.Max(latest, elapsed * (double)BattleInstance.FrameRate / MicrosecondsPerSecond);
            if (IsPredictionReady)
            {
                // 同一时间样本生成基线和实际建议帧。RTT 与缓冲共同限速，不能用确认时的 RTT 重算基线。
                double halfRtt = _clock.RoundTripTime * 0.5 * BattleInstance.FrameRate / MicrosecondsPerSecond;
                BaseInputTargetFrameID = (ulong)(EstimatedServerFrame + halfRtt) + 1;
                TargetPredictionLeadFrames = halfRtt + TargetInputBufferFrames;
                PredictionLeadFrames = wasReady
                    ? PredictionLeadFrames + Math.Clamp(TargetPredictionLeadFrames - PredictionLeadFrames,
                        -LeadDecreasePerSecond * elapsedSeconds, LeadIncreasePerSecond * elapsedSeconds)
                    : TargetPredictionLeadFrames;
                double next = EstimatedServerFrame + PredictionLeadFrames;
                _predictionFrame = wasReady ? Math.Max(_predictionFrame, next) : next;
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
            _bufferSizing.Advance(elapsedSeconds, NetworkStats);
            UpdateTargets(latest, elapsedSeconds);
            if (latest != 0)
            {
                AdvanceRender(elapsedSeconds, sync.OldestServerFrameID, latest, !sync.IsStopped && elapsedSeconds < PauseSeconds);
            }
        }

        private void AdvanceRender(double elapsedSeconds, ulong oldest, ulong latest, bool trackUnderrun)
        {
            // 已在末端等待时，恢复的这一轮也不会消耗新余量。首帧等待、长暂停和同步停止不计。
            if (trackUnderrun && IsRenderReady && RenderBufferedFrames == 0)
            {
                NetworkStats.RecordUnderrun(false, elapsedSeconds);
            }
            // 此处余量对应上一次渲染结束时的状态。只有一份全量或已播到末端时，等新的权威帧。
            if (RenderBufferedFrames == 0 && latest == _lastSampleFrameID)
            {
                return;
            }

            if (!IsRenderReady || _renderFrame < oldest)
            {
                // 首批快照、跨缺口全量或播放端点已被覆盖。只有一帧时先显示静态姿态。
                IsRenderReady = latest - oldest >= TargetRenderBufferFrames;
                _renderFrame = IsRenderReady ? latest - TargetRenderBufferFrames : oldest;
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
            double speed = BattleInstance.FrameRate * RenderTimeScale;
            double next = _renderFrame + elapsedSeconds * speed;
            if (trackUnderrun && next >= latest)
            {
                // 只在首次触顶时计一次，持续时间只算本次推进超过端点的部分。
                NetworkStats.RecordUnderrun(true, (next - latest) / speed);
            }
            _renderFrame = Math.Min(latest, next);
            _sampleElapsedSeconds += elapsedSeconds;
            if (latest == _lastSampleFrameID)
            {
                return;
            }

            // 两份快照之间余量自然下降。只在最新帧变化时采一次推进后的余量，
            // 避免高帧率重复采到低谷，也避免一次批量应用产生多个零间隔样本。
            _lastSampleFrameID = latest;
            _renderTimeScaleController.Sample(RenderBufferedFrames, TargetRenderBufferFrames, _sampleElapsedSeconds);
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
            _snapshotSilenceSeconds = 0;
            NetworkStats.UnInit();
            _bufferSizing.Reset(true);
            BattleStartTimeUs = 0;
            HasServerTime = false;
            EstimatedServerFrame = 0;
            IsPredictionReady = false;
            BaseInputTargetFrameID = 0;
            TargetPredictionLeadFrames = 0;
            PredictionLeadFrames = 0;
            _predictionFrame = 0;
            IsRenderReady = false;
            _renderFrame = 0;
            ResetRenderSampling(0);
        }
    }
}
