using System;

namespace ShareLibrary.Randomness
{
    /// <summary>单线程使用的独立伪随机序列。相同初始状态、调用顺序和参数产生相同结果。</summary>
    public sealed class DeterministicRandom
    {
        private Pcg32 _generator;

        /// <summary>seed 支持全部 64 位，stream 为 0 到 2^63 - 1 的随机流编号。</summary>
        public DeterministicRandom(ulong seed, ulong stream = 0)
        {
            _generator = new Pcg32(seed, stream);
        }

        public uint NextUInt() => _generator.NextUInt();

        /// <summary>连续取两个 32 位输出，先取高位再取低位。</summary>
        public ulong NextULong() => ((ulong)NextUInt() << 32) | NextUInt();

        /// <summary>取一次 32 位输出，最低位为 1 时返回 true。</summary>
        public bool NextBool() => (NextUInt() & 1u) != 0;

        public int NextInt(int maxExclusive) => NextInt(0, maxExclusive);

        /// <summary>均匀采样左闭右开区间。仅有一个可选值时不消耗随机数。</summary>
        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "The upper bound must exceed the lower bound.");
            }

            // 跨越零的区间宽度可能超过 Int32.MaxValue，偏移量与下界相加后才转回 int。
            uint width = (uint)((long)maxExclusive - minInclusive);
            return (int)(minInclusive + (long)_generator.NextBelow(width));
        }

        /// <summary>以 numerator / denominator 的概率返回 true。必然与不可能事件均不推进序列。</summary>
        public bool Chance(int numerator, int denominator)
        {
            if (denominator <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(denominator));
            }
            if (numerator < 0 || numerator > denominator)
            {
                throw new ArgumentOutOfRangeException(nameof(numerator));
            }
            return numerator == denominator || (numerator != 0 && _generator.NextBelow((uint)denominator) < (uint)numerator);
        }

        /// <summary>按指定种子和随机流重新开始。省略 stream 时使用流 0。</summary>
        public void Reset(ulong seed, ulong stream = 0) => _generator = new Pcg32(seed, stream);

        public RandomState CaptureState() => _generator.CaptureState();

        /// <summary>同时恢复序列位置与随机流，不执行种子初始化或额外采样。</summary>
        public void RestoreState(RandomState state) => _generator = new Pcg32(state);
    }
}
