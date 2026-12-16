using System;
using System.Numerics;

namespace FixedNumerics
{
    public static class FixedMath
    {
        public static FixedPoint Abs(FixedPoint value) => value < FixedPoint.Zero ? -value : value;
        public static int Sign(FixedPoint value) => Math.Sign(value.Raw);
        public static FixedPoint Min(FixedPoint left, FixedPoint right) => left < right ? left : right;
        public static FixedPoint Max(FixedPoint left, FixedPoint right) => left > right ? left : right;

        /// <summary>直接求向下取整的整数商，避免定点除法先截断使负数落入相邻网格。</summary>
        public static long FloorRatio(FixedPoint value, FixedPoint divisor)
        {
            long quotient = Math.DivRem(value.Raw, divisor.Raw, out long remainder);
            return remainder != 0 && (remainder < 0) != (divisor.Raw < 0) ? quotient - 1 : quotient;
        }

        public static FixedPoint Clamp(FixedPoint value, FixedPoint minimum, FixedPoint maximum)
        {
            if (minimum > maximum)
            {
                throw new ArgumentException("Minimum must not exceed maximum.", nameof(minimum));
            }
            return value < minimum ? minimum : value > maximum ? maximum : value;
        }

        public static FixedPoint Clamp01(FixedPoint value) => Clamp(value, FixedPoint.Zero, FixedPoint.One);
        public static FixedPoint Sqr(FixedPoint value) => value * value;

        public static FixedPoint Floor(FixedPoint value)
        {
            return FixedPoint.FromInt(value.ToLong() - (value.Raw % FixedPoint.Scale < 0 ? 1 : 0));
        }

        public static FixedPoint Ceil(FixedPoint value)
        {
            return FixedPoint.FromInt(value.ToLong() + (value.Raw % FixedPoint.Scale > 0 ? 1 : 0));
        }

        /// <summary>取最近的整数，半整数向远离零的方向取整。</summary>
        public static FixedPoint Round(FixedPoint value)
        {
            long remainder = value.Raw % FixedPoint.Scale;
            long increment = Math.Abs(remainder) * 2 >= FixedPoint.Scale ? Math.Sign(remainder) : 0;
            return FixedPoint.FromInt(value.ToLong() + increment);
        }

        /// <summary>计算非负数的平方根，向下取到最近的可表示值。</summary>
        public static FixedPoint Sqrt(FixedPoint value)
        {
            if (value < FixedPoint.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }
            long root = value.Raw <= long.MaxValue / FixedPoint.Scale
                ? FixedArithmetic.IntegerSqrt(value.Raw * FixedPoint.Scale)
                : FixedArithmetic.IntegerSqrt((BigInteger)value.Raw * FixedPoint.Scale);
            return FixedPoint.FromRaw(root);
        }

        public static FixedPoint Lerp(FixedPoint start, FixedPoint end, FixedPoint amount)
        {
            long t = Clamp01(amount).Raw;
            return FixedArithmetic.CombineProducts(start.Raw, FixedPoint.Scale - t, end.Raw, t);
        }

        public static FixedPoint MoveTowards(FixedPoint current, FixedPoint target, FixedPoint maxDistance)
        {
            if (maxDistance < FixedPoint.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(maxDistance));
            }
            // 先判断这一步是否越过数值范围；目标在范围内，此时可直接到达。
            if (current < target)
            {
                return current.Raw > long.MaxValue - maxDistance.Raw ? target : Min(current + maxDistance, target);
            }
            return current.Raw < long.MinValue + maxDistance.Raw ? target : Max(current - maxDistance, target);
        }
    }
}
