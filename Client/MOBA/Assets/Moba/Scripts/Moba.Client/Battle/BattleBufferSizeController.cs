using System;

namespace Moba.Client
{
    /// <summary>根据上下行独立样本自适应调节缓冲大小。替换策略时不需要处理确认、回放或推进时间轴。</summary>
    internal sealed class BattleBufferSizeController
    {
        private const double InitialFrames = 1;
        private const double EvaluationSeconds = 1;
        private const int DecreaseEvaluations = 3;
        private double _elapsed;
        private int _inputLower;
        private int _renderLower;

        internal bool Enabled { get; private set; } = true;
        internal double InputFrames { get; private set; } = InitialFrames;
        internal double RenderFrames { get; private set; } = InitialFrames;

        internal void Advance(double seconds, ClientBattleNetworkStats stats)
        {
            if (!Enabled)
            {
                return;
            }
            _elapsed += seconds;
            if (_elapsed < EvaluationSeconds)
            {
                return;
            }
            _elapsed %= EvaluationSeconds;

            // 稀疏输入只在新确认到来后评估。即使下行每秒都有样本，也不反复使用上一次的输入证据。
            if (stats.HasNewInput && stats.InputSampleCount >= 16)
            {
                double desired = Math.Clamp(stats.RequiredInputBufferP95, 0, 2);
                InputFrames = Adjust(InputFrames, desired, 0, ref _inputLower);
            }
            if (stats.HasNewSnapshot && stats.SnapshotSampleCount >= 60)
            {
                double jitter = stats.SnapshotDelayP95 - stats.SnapshotDelayP50;
                RenderFrames = Adjust(RenderFrames, Math.Clamp(1 + jitter, 1, 3), 0.15, ref _renderLower);
            }
            stats.MarkEvaluated();
        }

        // 上调立即生效。连续三次有效评估都偏低才下调，回到死区就重新计数。
        private static double Adjust(double current, double desired, double deadband, ref int lower)
        {
            if (desired < current - deadband)
            {
                ++lower;
                if (lower < DecreaseEvaluations)
                {
                    return current;
                }
            }
            lower = 0;
            return Math.Abs(desired - current) > deadband ? desired : current;
        }

        internal void ResetRender()
        {
            RenderFrames = InitialFrames;
            _renderLower = 0;
        }

        internal void Reset(bool enabled)
        {
            Enabled = enabled;
            _elapsed = 0;
            InputFrames = InitialFrames;
            _inputLower = 0;
            ResetRender();
        }
    }
}
