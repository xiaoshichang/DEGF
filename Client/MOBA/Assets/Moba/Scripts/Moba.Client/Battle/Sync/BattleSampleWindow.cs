using System;

namespace Moba.Client
{
    /// <summary>定长滑动窗口。仅查询分位数时排序副本，同一批样本的多次查询共用结果。</summary>
    internal sealed class BattleSampleWindow
    {
        private readonly double[] _samples;
        private readonly double[] _sorted;
        private int _next;
        private bool _dirty;

        internal BattleSampleWindow(int capacity)
        {
            _samples = new double[capacity];
            _sorted = new double[capacity];
        }

        internal int Count { get; private set; }

        internal void Add(double value)
        {
            _samples[_next] = value;
            _next = (_next + 1) % _samples.Length;
            Count = Math.Min(Count + 1, _samples.Length);
            _dirty = true;
        }

        // 最近秩，百分位从 1 到 100。帧数离散时不在两个样本之间插值。
        internal double Percentile(int percent)
        {
            if (Count == 0)
            {
                return 0;
            }
            if (_dirty)
            {
                Array.Copy(_samples, _sorted, Count);
                Array.Sort(_sorted, 0, Count);
                _dirty = false;
            }
            return _sorted[(Count * percent - 1) / 100];
        }

        internal double NegativeRate()
        {
            int negative = 0;
            for (int i = 0; i < Count; ++i)
            {
                if (_samples[i] < 0)
                {
                    ++negative;
                }
            }
            return Count == 0 ? 0 : (double)negative / Count;
        }

        internal void Clear()
        {
            Count = _next = 0;
            _dirty = false;
        }
    }
}
