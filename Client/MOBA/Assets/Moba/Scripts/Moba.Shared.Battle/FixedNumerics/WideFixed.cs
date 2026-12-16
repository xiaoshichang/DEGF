using System;
using System.Numerics;

namespace FixedNumerics
{
    /// <summary>保留加、减、乘的完整精度。只在求商或根式的最终结果时转换为 FixedPoint。</summary>
    public readonly struct WideFixed : IEquatable<WideFixed>, IComparable<WideFixed>
    {
        // 数值为 coefficient / Scale^power。连续乘积不缩放，只有加减和比较才需要对齐。
        private readonly BigInteger _coefficient;
        private readonly int _power;

        private WideFixed(BigInteger coefficient, int power)
        {
            _coefficient = coefficient;
            _power = coefficient.IsZero ? 0 : power;
        }

        public int Sign => _coefficient.Sign;
        public bool IsZero => _coefficient.IsZero;
        public static implicit operator WideFixed(int value) => new WideFixed(value, 0);
        public static implicit operator WideFixed(FixedPoint value) => new WideFixed(value.Raw, 1);
        public static WideFixed Abs(WideFixed value) => value.Sign < 0 ? -value : value;
        public static WideFixed operator -(WideFixed value) => new WideFixed(-value._coefficient, value._power);

        public static WideFixed operator +(WideFixed left, WideFixed right)
        {
            int power = Math.Max(left._power, right._power);
            return new WideFixed(left.Align(power) + right.Align(power), power);
        }

        public static WideFixed operator -(WideFixed left, WideFixed right) => left + (-right);

        public static WideFixed operator *(WideFixed left, WideFixed right)
        {
            return new WideFixed(left._coefficient * right._coefficient, left._power + right._power);
        }

        private BigInteger Align(int power)
        {
            int shift = power - _power;
            if (shift == 0 || IsZero)
            {
                return _coefficient;
            }
            return shift == 1 ? _coefficient * FixedPoint.Scale : _coefficient * BigInteger.Pow(FixedPoint.Scale, shift);
        }

        /// <summary>将 numerator / denominator 向零截断到定点数精度。</summary>
        public static FixedPoint Divide(WideFixed numerator, WideFixed denominator)
        {
            int power = Math.Max(numerator._power, denominator._power + 1);
            return FixedPoint.FromRaw((long)(numerator.Align(power) / denominator.Align(power - 1)));
        }

        /// <summary>计算 (a + b * sqrt(r)) / d。根式与有理项合并后只向零截断一次。</summary>
        public static FixedPoint EvaluateRoot(WideFixed a, WideFixed b, WideFixed r, WideFixed d)
        {
            if (r.Sign < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(r));
            }
            if (b.IsZero || r.IsZero)
            {
                return Divide(a, d);
            }

            // 分子乘 Scale^power，分母少乘一次 Scale，使最终整数商正好是定点数的存储值。
            WideFixed square = b * b * r;
            int power = Math.Max(Math.Max(a._power, d._power + 1), (square._power + 1) / 2);
            BigInteger linear = a.Align(power);
            BigInteger radicand = square.Align(2 * power);
            BigInteger root = FixedArithmetic.WideSqrt(radicand);

            // 统一为减根式。若差为正且根不整，先扣除非整数尾数对截断的影响。
            BigInteger difference = (b.Sign > 0 ? -linear : linear) - root;
            if (difference.Sign > 0 && root * root != radicand)
            {
                --difference;
            }
            BigInteger result = (b.Sign > 0 ? -difference : difference) / d.Align(power - 1);
            return FixedPoint.FromRaw((long)result);
        }

        public int CompareTo(WideFixed other)
        {
            int power = Math.Max(_power, other._power);
            return Align(power).CompareTo(other.Align(power));
        }

        public bool Equals(WideFixed other) => CompareTo(other) == 0;
        public override bool Equals(object obj) => obj is WideFixed value && Equals(value);

        public override int GetHashCode()
        {
            BigInteger value = _coefficient;
            int power = _power;
            while (power > 0 && value % FixedPoint.Scale == 0)
            {
                value /= FixedPoint.Scale;
                --power;
            }
            return unchecked(value.GetHashCode() * 397 ^ power);
        }

        public static bool operator ==(WideFixed left, WideFixed right) => left.Equals(right);
        public static bool operator !=(WideFixed left, WideFixed right) => !left.Equals(right);
        public static bool operator <(WideFixed left, WideFixed right) => left.CompareTo(right) < 0;
        public static bool operator >(WideFixed left, WideFixed right) => left.CompareTo(right) > 0;
        public static bool operator <=(WideFixed left, WideFixed right) => left.CompareTo(right) <= 0;
        public static bool operator >=(WideFixed left, WideFixed right) => left.CompareTo(right) >= 0;
    }
}
