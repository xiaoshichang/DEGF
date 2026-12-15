using System;

namespace FixedTick
{
    /// <summary>以整数比例在非负毫秒数和逻辑帧数之间换算，最终结果超出目标类型时抛出 OverflowException。</summary>
    public static class FixedTickMath
    {
        private const uint MillisecondsPerSecond = 1000;

        public static ulong MillisecondsToTicksFloor(long milliseconds, int tickRate) => MillisecondsToTicks(milliseconds, tickRate, false);
        public static ulong MillisecondsToTicksCeil(long milliseconds, int tickRate) => MillisecondsToTicks(milliseconds, tickRate, true);
        public static long TicksToMillisecondsFloor(ulong ticks, int tickRate) => TicksToMilliseconds(ticks, tickRate, false);
        public static long TicksToMillisecondsCeil(ulong ticks, int tickRate) => TicksToMilliseconds(ticks, tickRate, true);

        internal static void ValidateTickRate(int tickRate)
        {
            if (tickRate <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tickRate));
            }
        }

        private static ulong MillisecondsToTicks(long milliseconds, int tickRate, bool roundUp)
        {
            if (milliseconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(milliseconds));
            }
            ValidateTickRate(tickRate);
            return ConvertUnits((ulong)milliseconds, MillisecondsPerSecond, (uint)tickRate, roundUp);
        }

        private static long TicksToMilliseconds(ulong ticks, int tickRate, bool roundUp)
        {
            ValidateTickRate(tickRate);
            return checked((long)ConvertUnits(ticks, (uint)tickRate, MillisecondsPerSecond, roundUp));
        }

        private static ulong ConvertUnits(ulong value, uint sourceRate, uint targetRate, bool roundUp)
        {
            // 先分离整秒，只有不足一秒的余数需要乘目标频率后再做除法。
            ulong seconds = value / sourceRate;
            ulong fraction = value % sourceRate * targetRate;
            ulong adjustment = roundUp ? sourceRate - 1u : 0u;
            return checked(seconds * targetRate + (fraction + adjustment) / sourceRate);
        }
    }
}
