using System;

namespace ShareLibrary.Randomness
{
    /// <summary>PCG-XSH-RR 64/32。每个生成器独占一个实例，状态推进采用模 2^64 运算。</summary>
    internal struct Pcg32
    {
        private const ulong Multiplier = 6364136223846793005UL;
        private readonly ulong _increment;
        private ulong _state;

        internal Pcg32(ulong seed, ulong stream)
        {
            if (stream > long.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(stream), "The stream number must fit in 63 bits.");
            }

            // 标准初始化从零推进一次，加入种子，再推进一次。第一次推进的结果恰好是增量。
            _increment = (stream << 1) | 1UL;
            _state = unchecked((_increment + seed) * Multiplier + _increment);
        }

        internal Pcg32(RandomState snapshot)
        {
            snapshot.EnsureValid();
            _state = snapshot.State;
            _increment = snapshot.Increment;
        }

        internal RandomState CaptureState() => new RandomState(_state, _increment);

        internal uint NextUInt()
        {
            ulong previous = _state;
            _state = unchecked(previous * Multiplier + _increment);
            uint bits = unchecked((uint)((previous ^ (previous >> 18)) >> 27));
            int rotation = (int)(previous >> 59);
            return (bits >> rotation) | (bits << ((32 - rotation) & 31));
        }

        /// <summary>调用方保证 bound 非零。排除不能组成完整区间的前缀，消除直接取模的偏差。</summary>
        internal uint NextBelow(uint bound)
        {
            if (bound == 1)
            {
                return 0;
            }

            uint threshold = unchecked(0u - bound) % bound;
            uint sample;
            do
            {
                sample = NextUInt();
            }
            while (sample < threshold);
            return sample % bound;
        }
    }
}
