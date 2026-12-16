using System;
using System.Numerics;

namespace FixedTick
{
    /// <summary>单线程固定步长时钟。调用方提供时间增量并决定每次消费的帧数。</summary>
    public sealed class FixedTickClock
    {
        // 不足一帧的分子，分母为 Frequency。每次累计后都满足 0 <= _remainder < Frequency。
        private long _remainder;

        public FixedTickClock(int frameRate, long frequency)
        {
            FixedFrameMath.ValidateFrameRate(frameRate);
            if (frequency <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(frequency));
            }
            FrameRate = frameRate;
            Frequency = frequency;
        }

        /// <summary>每秒逻辑帧数。</summary>
        public int FrameRate { get; }

        /// <summary>外部时间源每秒的计数，与 Advance 的输入使用相同单位。</summary>
        public long Frequency { get; }

        /// <summary>最近已消费的帧号，初始值为 0。</summary>
        public ulong CurrentFrameID { get; private set; }

        public long PendingFrames { get; private set; }
        public bool HasPendingFrame => PendingFrames != 0;

        /// <summary>距下一帧还需的时间源计数，向上取整。已有可消费帧时返回零。</summary>
        public long TimeUntilNextFrame => HasPendingFrame ? 0 : 1 + (Frequency - _remainder - 1) / FrameRate;

        /// <summary>仅供表现插值的分数帧进度，范围为 [0, 1)，不包含积压的完整帧。</summary>
        public double InterpolationAlpha
        {
            get
            {
                // 大计数转 double 后相邻整数可能相同，限制到小于 1 的最大 double。
                const double maxAlpha = 0.9999999999999999;
                return Math.Min((double)_remainder / Frequency, maxAlpha);
            }
        }

        /// <summary>累积非负时间增量，不推进帧号。若积压帧数溢出，保留调用前的全部状态。</summary>
        public void Advance(long elapsed)
        {
            if (elapsed < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(elapsed));
            }

            long added;
            long remainder;
            if (elapsed <= (long.MaxValue - _remainder) / FrameRate)
            {
                added = Math.DivRem(elapsed * FrameRate + _remainder, Frequency, out remainder);
            }
            else
            {
                // 中间乘积可能溢出，即使除以频率后的完整帧数仍可表示。
                BigInteger total = (BigInteger)elapsed * FrameRate + _remainder;
                added = (long)BigInteger.DivRem(total, Frequency, out var fraction);
                remainder = (long)fraction;
            }

            PendingFrames = checked(PendingFrames + added);
            _remainder = remainder;
        }

        /// <summary>消费一个完整帧并返回该帧的上下文。预算不足时返回 false 和默认上下文。</summary>
        public bool TryConsumeFrame(out FixedFrameContext context)
        {
            if (!HasPendingFrame)
            {
                context = default;
                return false;
            }

            context = new FixedFrameContext(checked(CurrentFrameID + 1), FrameRate);
            CurrentFrameID = context.FrameID;
            --PendingFrames;
            return true;
        }

        /// <summary>以已完成帧号重建时间基准，清空待执行帧和分数余量，保留帧率与时间源频率。</summary>
        public void Reset(ulong currentFrameID = 0)
        {
            CurrentFrameID = currentFrameID;
            PendingFrames = 0;
            _remainder = 0;
        }
    }
}
