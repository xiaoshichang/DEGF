using System;
using System.Numerics;

namespace FixedNumerics
{
    /// <summary>集中处理定点运算的中间精度。常用范围走整数路径，仅在中间量可能溢出时扩宽。</summary>
    internal static class FixedArithmetic
    {
        // 两个分量各自的绝对值不超过 Int32.MaxValue 时，两个乘积的和与差都能存入 Int64。
        internal static bool FitsComponent(long value) => value >= -int.MaxValue && value <= int.MaxValue;

        internal static FixedPoint CombineProducts(long a, long b, long c, long d, bool subtract = false)
        {
            if (FitsComponent(a) && FitsComponent(b) && FitsComponent(c) && FitsComponent(d))
            {
                long sum = subtract ? a * b - c * d : a * b + c * d;
                return FixedPoint.FromRaw(sum / FixedPoint.Scale);
            }
            BigInteger first = (BigInteger)a * b;
            BigInteger second = (BigInteger)c * d;
            return FixedPoint.FromRaw((long)((subtract ? first - second : first + second) / FixedPoint.Scale));
        }

        // 逐对读取二进制位，得到向下取整的整数平方根，输入为非负数。
        internal static long IntegerSqrt(long value)
        {
            long bit = 1L << 62;
            while (bit > value)
            {
                bit >>= 2;
            }
            long root = 0;
            while (bit != 0)
            {
                if (value >= root + bit)
                {
                    value -= root + bit;
                    root = (root >> 1) + bit;
                }
                else
                {
                    root >>= 1;
                }
                bit >>= 2;
            }
            return root;
        }

        internal static long IntegerSqrt(BigInteger value)
        {
            return (long)WideSqrt(value);
        }

        // 几何判别式的平方根可能超出 Int64，先保留完整结果，最后再量化为定点数。
        internal static BigInteger WideSqrt(BigInteger value)
        {
            if (value <= long.MaxValue)
            {
                return IntegerSqrt((long)value);
            }

            // 以字节长度估算平方根的上界，再自上而下迭代。
            BigInteger root = BigInteger.One << (value.GetByteCount(isUnsigned: true) * 4);
            while (true)
            {
                BigInteger next = (root + value / root) >> 1;
                if (next >= root)
                {
                    return root;
                }
                root = next;
            }
        }
    }
}
