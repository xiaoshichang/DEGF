using System;

namespace Moba.Client
{
    /// <summary>
    /// 根据缓冲样本计算表现时间轴的推进倍率，独立于 Unity 全局时间缩放。时间轴负责采样时机、播放边界和重置。
    /// 更换调速算法时保留 Reset / Sample 入口，算法不持有时钟、快照或帧号。
    /// </summary>
    internal sealed class BattleRenderTimeScaleController
    {
        private const double SmoothTimeSeconds = 0.1;
        private const double DeadbandFrames = 0.15;
        private const double Kp = 0.05; // 每多积压 1 帧有效误差，倍率提高 5%。
        private const double MinTimeScale = 0.95;
        private const double MaxTimeScale = 1.05;

        internal double TimeScale { get; private set; } = 1.0;
        internal double SmoothedBufferedFrames { get; private set; }

        /// <summary>直接用实际余量建立基准，避免旧样本影响新一段播放。</summary>
        internal void Reset(double bufferedFrames)
        {
            SmoothedBufferedFrames = bufferedFrames;
            TimeScale = 1.0;
        }

        /// <summary>输入为本轮推进后的余量、目标余量（帧）与两次有效采样的间隔（秒）。</summary>
        internal void Sample(double bufferedFrames, double targetFrames, double elapsedSeconds)
        {
            // EMA 按实际采样间隔计算权重。集中到达的多帧只算一次，时间常数不随渲染帧率改变。
            double alpha = 1.0 - Math.Exp(-elapsedSeconds / SmoothTimeSeconds);
            SmoothedBufferedFrames += (bufferedFrames - SmoothedBufferedFrames) * alpha;

            // P 控制只使用超出死区的误差，使倍率在死区边缘连续。余量偏多加速，偏少减速。
            double error = SmoothedBufferedFrames - targetFrames;
            double effectiveError = Math.Sign(error) * Math.Max(0.0, Math.Abs(error) - DeadbandFrames);
            TimeScale = Math.Clamp(1.0 + Kp * effectiveError, MinTimeScale, MaxTimeScale);
        }
    }
}
