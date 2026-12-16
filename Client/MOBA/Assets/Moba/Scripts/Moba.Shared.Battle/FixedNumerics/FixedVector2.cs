using System;
using System.Numerics;

namespace FixedNumerics
{
    public readonly struct FixedVector2 : IEquatable<FixedVector2>
    {
        public FixedVector2(FixedPoint x, FixedPoint y)
        {
            X = x;
            Y = y;
        }

        public FixedPoint X { get; }
        public FixedPoint Y { get; }
        public static FixedVector2 Zero => default;
        public static FixedVector2 One => new FixedVector2(1, 1);
        public static FixedVector2 UnitX => new FixedVector2(1, 0);
        public static FixedVector2 UnitY => new FixedVector2(0, 1);
        public FixedVector2 Normalized => Normalize(this);
        public FixedPoint LengthSquared => Dot(this, this);

        /// <summary>直接从未缩放的平方和开方，避免短向量的长度被量化为零。</summary>
        public FixedPoint Length
        {
            get
            {
                long x = X.Raw;
                long y = Y.Raw;
                long length = FixedArithmetic.FitsComponent(x) && FixedArithmetic.FitsComponent(y)
                    ? FixedArithmetic.IntegerSqrt(x * x + y * y)
                    : FixedArithmetic.IntegerSqrt((BigInteger)x * x + (BigInteger)y * y);
                return FixedPoint.FromRaw(length);
            }
        }

        public static FixedPoint Distance(FixedVector2 a, FixedVector2 b) => (a - b).Length;
        public static FixedPoint DistanceSquared(FixedVector2 a, FixedVector2 b) => (a - b).LengthSquared;

        /// <summary>精确判断距离是否不超过两个非负长度之和，不对平方距离或阈值提前量化。</summary>
        public static bool WithinDistance(FixedVector2 a, FixedVector2 b, FixedPoint distance, FixedPoint allowance = default)
        {
            if (distance < FixedPoint.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(distance));
            }
            if (allowance < FixedPoint.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(allowance));
            }

            // 先按分量剔除，保证余下的平方和不会溢出。
            if (distance.Raw <= int.MaxValue - allowance.Raw
                && FixedArithmetic.FitsComponent(a.X.Raw) && FixedArithmetic.FitsComponent(a.Y.Raw)
                && FixedArithmetic.FitsComponent(b.X.Raw) && FixedArithmetic.FitsComponent(b.Y.Raw))
            {
                long limit = distance.Raw + allowance.Raw;
                long dx = a.X.Raw - b.X.Raw;
                long dy = a.Y.Raw - b.Y.Raw;
                return Math.Abs(dx) <= limit && Math.Abs(dy) <= limit && dx * dx + dy * dy <= limit * limit;
            }

            WideFixed x = (WideFixed)a.X - b.X;
            WideFixed y = (WideFixed)a.Y - b.Y;
            WideFixed threshold = (WideFixed)distance + allowance;
            return x * x + y * y <= threshold * threshold;
        }

        public static FixedPoint Dot(FixedVector2 a, FixedVector2 b)
        {
            return FixedArithmetic.CombineProducts(a.X.Raw, b.X.Raw, a.Y.Raw, b.Y.Raw);
        }

        public static FixedPoint Cross(FixedVector2 a, FixedVector2 b)
        {
            return FixedArithmetic.CombineProducts(a.X.Raw, b.Y.Raw, a.Y.Raw, b.X.Raw, subtract: true);
        }

        public static bool TryNormalize(FixedVector2 value, out FixedVector2 result)
        {
            if (value == Zero)
            {
                result = Zero;
                return false;
            }
            result = Step(Zero, value, FixedPoint.One, stopAtTarget: false);
            return true;
        }

        public static FixedVector2 Normalize(FixedVector2 value)
        {
            if (!TryNormalize(value, out var result))
            {
                throw new InvalidOperationException("Cannot normalize a zero vector.");
            }
            return result;
        }

        public static FixedVector2 Lerp(FixedVector2 start, FixedVector2 end, FixedPoint amount)
        {
            return new FixedVector2(FixedMath.Lerp(start.X, end.X, amount), FixedMath.Lerp(start.Y, end.Y, amount));
        }

        /// <summary>最多前进指定距离。可达时返回精确终点，否则按分量向零截断位移。</summary>
        public static FixedVector2 MoveTowards(FixedVector2 current, FixedVector2 target, FixedPoint maxDistance)
        {
            if (maxDistance < FixedPoint.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(maxDistance));
            }
            if (maxDistance == FixedPoint.Zero || current == target)
            {
                return current;
            }
            return Step(current, target, maxDistance, stopAtTarget: true);
        }

        private static FixedVector2 Step(FixedVector2 start, FixedVector2 end, FixedPoint distance, bool stopAtTarget)
        {
            if (FixedArithmetic.FitsComponent(start.X.Raw) && FixedArithmetic.FitsComponent(start.Y.Raw)
                && FixedArithmetic.FitsComponent(end.X.Raw) && FixedArithmetic.FitsComponent(end.Y.Raw)
                && FixedArithmetic.FitsComponent(distance.Raw))
            {
                long x = end.X.Raw - start.X.Raw;
                long y = end.Y.Raw - start.Y.Raw;
                if (FixedArithmetic.FitsComponent(x) && FixedArithmetic.FitsComponent(y))
                {
                    long squared = x * x + y * y;
                    if (stopAtTarget && squared <= distance.Raw * distance.Raw)
                    {
                        return end;
                    }
                    return start + new FixedVector2(Project(x * distance.Raw, squared), Project(y * distance.Raw, squared));
                }
            }

            BigInteger dx = (BigInteger)end.X.Raw - start.X.Raw;
            BigInteger dy = (BigInteger)end.Y.Raw - start.Y.Raw;
            BigInteger lengthSquared = dx * dx + dy * dy;
            if (stopAtTarget && lengthSquared <= (BigInteger)distance.Raw * distance.Raw)
            {
                return end;
            }
            return start + new FixedVector2(Project(dx * distance.Raw, lengthSquared), Project(dy * distance.Raw, lengthSquared));
        }

        // |分量| = sqrt((分量 * 距离)^2 / 长度平方)。只在最后量化，避免先归一化再乘距离造成的二次截断。
        private static FixedPoint Project(long numerator, long lengthSquared)
        {
            const long maxSquareRoot = 3037000499L; // floor(sqrt(Int64.MaxValue))
            if (numerator < -maxSquareRoot || numerator > maxSquareRoot)
            {
                return Project((BigInteger)numerator, lengthSquared);
            }
            long magnitude = FixedArithmetic.IntegerSqrt(numerator * numerator / lengthSquared);
            return FixedPoint.FromRaw(Math.Sign(numerator) * magnitude);
        }

        private static FixedPoint Project(BigInteger numerator, BigInteger lengthSquared)
        {
            long magnitude = FixedArithmetic.IntegerSqrt(numerator * numerator / lengthSquared);
            return FixedPoint.FromRaw(numerator.Sign * magnitude);
        }

        public static FixedVector2 operator +(FixedVector2 a, FixedVector2 b) => new FixedVector2(a.X + b.X, a.Y + b.Y);
        public static FixedVector2 operator -(FixedVector2 a, FixedVector2 b) => new FixedVector2(a.X - b.X, a.Y - b.Y);
        public static FixedVector2 operator -(FixedVector2 value) => new FixedVector2(-value.X, -value.Y);
        public static FixedVector2 operator *(FixedVector2 value, FixedPoint scale) => new FixedVector2(value.X * scale, value.Y * scale);
        public static FixedVector2 operator *(FixedPoint scale, FixedVector2 value) => value * scale;
        public static FixedVector2 operator /(FixedVector2 value, FixedPoint divisor) => new FixedVector2(value.X / divisor, value.Y / divisor);
        public static bool operator ==(FixedVector2 a, FixedVector2 b) => a.Equals(b);
        public static bool operator !=(FixedVector2 a, FixedVector2 b) => !a.Equals(b);

        public bool Equals(FixedVector2 other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is FixedVector2 other && Equals(other);
        public override int GetHashCode() => unchecked((X.GetHashCode() * 397) ^ Y.GetHashCode());
        public override string ToString() => $"({X}, {Y})";
    }
}
