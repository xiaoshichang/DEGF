using System;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>本局本人链路。窗口按有效样本计数，余量和延迟单位均为逻辑帧。</summary>
    public sealed class ClientBattleNetworkStats
    {
        private const int InputCapacity = 64;
        private readonly BattleSampleWindow _margins = new BattleSampleWindow(InputCapacity);
        private readonly BattleSampleWindow _required = new BattleSampleWindow(InputCapacity);
        private readonly BattleSampleWindow _delays = new BattleSampleWindow(120);
        private uint _ignoreThroughCommandSeq;
        private long _ignoreThroughTimeUs;

        public int InputSampleCount => _margins.Count;
        public double InputLateRate => _margins.NegativeRate();
        public double InputMarginP05 => _margins.Percentile(5);
        public double InputMarginP50 => _margins.Percentile(50);
        public double RequiredInputBufferP95 => _required.Percentile(95);
        public int SnapshotSampleCount => _delays.Count;
        public double SnapshotDelayP50 => _delays.Percentile(50);
        public double SnapshotDelayP95 => _delays.Percentile(95);
        public double SnapshotDelayP97 => _delays.Percentile(97);
        public int RenderUnderrunCount { get; private set; }
        public double RenderUnderrunSeconds { get; private set; }

        internal bool HasNewInput { get; private set; }
        internal bool HasNewSnapshot { get; private set; }

        internal void RecordInput(ClientBattleInputRecord record, sbyte margin)
        {
            if (record.Input.CommandSeq <= _ignoreThroughCommandSeq || record.BaseTargetFrameID == 0
                || margin == BattleFrameSnapshot.NoInputMargin)
            {
                return;
            }
            // 用发送时的实际建议帧消去已加的提前量，得到相对半 RTT 基线还需要多少帧。
            // 先转成有符号差值，减小提前量时实际建议帧也可能早于基线。
            double extra = (double)record.Input.TargetFrameID - record.BaseTargetFrameID;
            _margins.Add(margin);
            _required.Add(Math.Max(0, extra - margin));
            HasNewInput = true;
        }

        internal void RecordSnapshot(long serverTimeUs, long estimatedTimeUs)
        {
            if (serverTimeUs <= _ignoreThroughTimeUs)
            {
                return;
            }
            // 理论帧末到成功提交，包括服务端积压、传输和客户端等待。保留校时偏差，分位差会抵消固定偏移。
            _delays.Add((estimatedTimeUs - serverTimeUs) * (double)BattleInstance.FrameRate / 1_000_000);
            HasNewSnapshot = true;
        }

        internal void RecordUnderrun(bool started, double seconds)
        {
            if (started)
            {
                ++RenderUnderrunCount;
            }
            RenderUnderrunSeconds += seconds;
        }

        internal void MarkEvaluated() => HasNewInput = HasNewSnapshot = false;

        internal void ClearSnapshots(long ignoreThroughTimeUs)
        {
            _ignoreThroughTimeUs = ignoreThroughTimeUs;
            _delays.Clear();
            HasNewSnapshot = false;
        }

        // 暂停前发出的输入和已有积压仍按原规则提交，只排除统计样本。
        internal void ResetWindows(uint lastSentCommandSeq, long estimatedTimeUs)
        {
            _ignoreThroughCommandSeq = lastSentCommandSeq;
            _margins.Clear();
            _required.Clear();
            HasNewInput = false;
            ClearSnapshots(estimatedTimeUs);
        }

        internal void UnInit()
        {
            ResetWindows(0, 0);
            RenderUnderrunCount = 0;
            RenderUnderrunSeconds = 0;
        }
    }
}
