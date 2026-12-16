using System;

namespace FixedTick
{
    /// <summary>以整数比例在非负毫秒数和逻辑帧数之间换算，最终结果超出目标类型时抛出 OverflowException。</summary>
    public static class FixedFrameMath
    {
        private const uint MillisecondsPerSecond = 1000;

        public static ulong MillisecondsToFramesFloor(long milliseconds, int frameRate) => MillisecondsToFrames(milliseconds, frameRate, false);
        public static ulong MillisecondsToFramesCeil(long milliseconds, int frameRate) => MillisecondsToFrames(milliseconds, frameRate, true);
        public static long FramesToMillisecondsFloor(ulong frames, int frameRate) => FramesToMilliseconds(frames, frameRate, false);
        public static long FramesToMillisecondsCeil(ulong frames, int frameRate) => FramesToMilliseconds(frames, frameRate, true);

        internal static void ValidateFrameRate(int frameRate)
        {
            if (frameRate <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(frameRate));
            }
        }

        private static ulong MillisecondsToFrames(long milliseconds, int frameRate, bool roundUp)
        {
            if (milliseconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(milliseconds));
            }
            ValidateFrameRate(frameRate);
            return ConvertUnits((ulong)milliseconds, MillisecondsPerSecond, (uint)frameRate, roundUp);
        }

        private static long FramesToMilliseconds(ulong frames, int frameRate, bool roundUp)
        {
            ValidateFrameRate(frameRate);
            return checked((long)ConvertUnits(frames, (uint)frameRate, MillisecondsPerSecond, roundUp));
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
