using System;
using System.Globalization;
using System.Numerics;

namespace FixedNumerics
{
    /// <summary>不可变定点数。乘除与比例构造向零截断，结果超出范围时抛出 OverflowException。</summary>
    public readonly struct FixedPoint : IEquatable<FixedPoint>, IComparable<FixedPoint>
    {
        internal const long Scale = 10000;
        internal long Raw { get; }

        private FixedPoint(long raw)
        {
            Raw = raw;
        }

        internal static FixedPoint FromRaw(long raw) => new FixedPoint(raw);

        public static FixedPoint Zero => default;
        public static FixedPoint One => new FixedPoint(Scale);
        public static FixedPoint FromInt(long value) => new FixedPoint(checked(value * Scale));

        /// <summary>在除法前保留分子精度，大比例只对最终定点数结果检查范围。</summary>
        public static FixedPoint FromRatio(long numerator, long denominator)
        {
            if (numerator >= long.MinValue / Scale && numerator <= long.MaxValue / Scale)
            {
                return new FixedPoint(numerator * Scale / denominator);
            }
            return new FixedPoint((long)((BigInteger)numerator * Scale / denominator));
        }

        public int ToInt() => checked((int)(Raw / Scale));
        public long ToLong() => Raw / Scale;
        public float ToFloat() => (float)ToDouble();
        public double ToDouble() => (double)Raw / Scale;
        public decimal ToDecimal() => (decimal)Raw / Scale;

        public static implicit operator FixedPoint(int value) => FromInt(value);
        public static explicit operator FixedPoint(long value) => FromInt(value);
        public static explicit operator FixedPoint(decimal value) => new FixedPoint((long)(value * Scale));
        public static explicit operator FixedPoint(float value) => (FixedPoint)(decimal)value;
        public static explicit operator FixedPoint(double value) => (FixedPoint)(decimal)value;
        public static explicit operator int(FixedPoint value) => value.ToInt();
        public static explicit operator long(FixedPoint value) => value.ToLong();
        public static explicit operator float(FixedPoint value) => value.ToFloat();
        public static explicit operator double(FixedPoint value) => value.ToDouble();
        public static explicit operator decimal(FixedPoint value) => value.ToDecimal();

        public static FixedPoint operator +(FixedPoint left, FixedPoint right) => new FixedPoint(checked(left.Raw + right.Raw));
        public static FixedPoint operator -(FixedPoint left, FixedPoint right) => new FixedPoint(checked(left.Raw - right.Raw));
        public static FixedPoint operator -(FixedPoint value) => new FixedPoint(checked(-value.Raw));

        public static FixedPoint operator *(FixedPoint left, FixedPoint right)
        {
            if (FixedArithmetic.FitsComponent(left.Raw) && FixedArithmetic.FitsComponent(right.Raw))
            {
                return new FixedPoint(left.Raw * right.Raw / Scale);
            }
            return new FixedPoint((long)((BigInteger)left.Raw * right.Raw / Scale));
        }

        public static FixedPoint operator /(FixedPoint left, FixedPoint right) => FromRatio(left.Raw, right.Raw);
        public static bool operator ==(FixedPoint left, FixedPoint right) => left.Raw == right.Raw;
        public static bool operator !=(FixedPoint left, FixedPoint right) => left.Raw != right.Raw;
        public static bool operator <(FixedPoint left, FixedPoint right) => left.Raw < right.Raw;
        public static bool operator >(FixedPoint left, FixedPoint right) => left.Raw > right.Raw;
        public static bool operator <=(FixedPoint left, FixedPoint right) => left.Raw <= right.Raw;
        public static bool operator >=(FixedPoint left, FixedPoint right) => left.Raw >= right.Raw;

        public int CompareTo(FixedPoint other) => Raw.CompareTo(other.Raw);
        public bool Equals(FixedPoint other) => Raw == other.Raw;
        public override bool Equals(object obj) => obj is FixedPoint other && Equals(other);
        public override int GetHashCode() => Raw.GetHashCode();
        public override string ToString() => ToDecimal().ToString(CultureInfo.InvariantCulture);
    }
}
