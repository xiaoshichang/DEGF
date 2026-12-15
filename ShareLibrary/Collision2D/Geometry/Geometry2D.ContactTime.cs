using FixedNumerics;

namespace Collision2D
{
    public static partial class Geometry2D
    {
        // 保留首次接触的精确根 t = (a - sqrt(r)) / d，d > 0。所有候选比较和接触点计算都在量化之前进行。
        private readonly struct ContactTime
        {
            private readonly WideFixed _a;
            private readonly WideFixed _r;
            private readonly WideFixed _d;

            public ContactTime(WideFixed a, WideFixed r, WideFixed d)
            {
                _a = a;
                _r = r;
                _d = d;
            }

            public bool IsSet => !_d.IsZero;
            public bool InRange => SignAt(0, 1) >= 0 && SignAt(1, -1) >= 0;

            // 判断 start + delta * t 的符号。先区分正负，再平方以免引入伪根。
            public int SignAt(WideFixed start, WideFixed delta)
            {
                WideFixed offset = start * _d + delta * _a;
                if (_r.IsZero || delta.IsZero)
                {
                    return offset.Sign;
                }
                if (offset.Sign != delta.Sign)
                {
                    return -delta.Sign;
                }
                return delta.Sign * (offset * offset).CompareTo(delta * delta * _r);
            }

            public FixedPoint Evaluate(WideFixed start, WideFixed delta, WideFixed divisor)
            {
                return WideFixed.EvaluateRoot(start * _d + delta * _a, -delta, _r, divisor * _d);
            }

            public FixedVector2 Evaluate(WideVector start, WideVector delta, WideFixed divisor)
            {
                return new FixedVector2(Evaluate(start.X, delta.X, divisor), Evaluate(start.Y, delta.Y, divisor));
            }

            public bool EarlierThan(ContactTime other)
            {
                // 比较 x + sqrt(left) 和 sqrt(right)，将 x 化为非负后两边可安全平方。
                WideFixed x = _a * other._d - other._a * _d;
                WideFixed left = other._r * _d * _d;
                WideFixed right = _r * other._d * other._d;
                return x.Sign < 0 ? CompareRoots(-x, right, left) > 0 : CompareRoots(x, left, right) < 0;
            }

            private static int CompareRoots(WideFixed x, WideFixed left, WideFixed right)
            {
                WideFixed difference = right - left - x * x;
                if (difference.Sign < 0)
                {
                    return 1;
                }
                return (4 * x * x * left).CompareTo(difference * difference);
            }
        }
    }
}
