using System.Diagnostics;

namespace DE.Share.Foundation
{
    /// <summary>当前进程使用的单调时间基准。跨进程只交换微秒值，不直接比较 Stopwatch 原始计数。</summary>
    public static class MonotonicTime
    {
        public static long NowMicroseconds
        {
            get
            {
                long ticks = Stopwatch.GetTimestamp();
                long frequency = Stopwatch.Frequency;
                return ticks / frequency * 1_000_000 + ticks % frequency * 1_000_000 / frequency;
            }
        }
    }
}
