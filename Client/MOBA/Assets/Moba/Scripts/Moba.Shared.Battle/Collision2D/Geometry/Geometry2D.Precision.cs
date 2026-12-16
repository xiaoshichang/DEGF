using FixedNumerics;

namespace Collision2D
{
    /// <summary>二维闭集的无状态几何查询。接触边界视为相交，所有输入均使用同一坐标系。</summary>
    public static partial class Geometry2D
    {
        // 减法先扩宽，允许两个合法端点跨越整个定点数范围。
        internal readonly struct WideVector
        {
            public readonly WideFixed X;
            public readonly WideFixed Y;

            public WideVector(WideFixed x, WideFixed y)
            {
                X = x;
                Y = y;
            }

            public WideVector(FixedVector2 point) : this(point.X, point.Y)
            {
            }

            public WideFixed Squared => Dot(this);
            public WideFixed Dot(WideVector other) => X * other.X + Y * other.Y;
            public WideFixed Cross(WideVector other) => X * other.Y - Y * other.X;
            public WideVector Perpendicular => new WideVector(-Y, X);
            public static WideVector operator -(WideVector a, WideVector b) => new WideVector(a.X - b.X, a.Y - b.Y);
            public static WideVector operator +(WideVector a, WideVector b) => new WideVector(a.X + b.X, a.Y + b.Y);
            public static WideVector operator *(WideVector a, WideFixed scale) => new WideVector(a.X * scale, a.Y * scale);
        }

        // 点到线段或矩形的投影差向量为 Offset / Divisor，保留分母直到完成距离或半径比较。
        private readonly struct Projection
        {
            private readonly WideVector _offset;
            private readonly WideFixed _divisor;

            public Projection(WideVector offset, WideFixed divisor)
            {
                _offset = offset;
                _divisor = divisor;
            }

            public bool Within(WideFixed radius)
            {
                WideFixed limit = _divisor * radius;
                return _offset.Squared <= limit * limit;
            }

            public FixedPoint Distance(WideFixed radius, bool squared)
            {
                WideFixed lengthSquared = _offset.Squared;
                WideFixed limit = _divisor * radius;
                if (lengthSquared <= limit * limit)
                {
                    return FixedPoint.Zero;
                }
                if (!squared)
                {
                    return WideFixed.EvaluateRoot(-limit, 1, lengthSquared, _divisor);
                }
                // (sqrt(lengthSquared) - limit)^2 / divisor^2。
                return WideFixed.EvaluateRoot(lengthSquared + limit * limit, -2 * limit, lengthSquared, _divisor * _divisor);
            }

            public FixedVector2 Closest(FixedVector2 point, WideFixed radius)
            {
                if (Within(radius))
                {
                    return point;
                }
                WideFixed squared = _offset.Squared;
                return new FixedVector2(ClosestAxis(point.X, _offset.X, radius, squared), ClosestAxis(point.Y, _offset.Y, radius, squared));
            }

            private FixedPoint ClosestAxis(WideFixed coordinate, WideFixed offset, WideFixed radius, WideFixed squared)
            {
                WideFixed center = coordinate * _divisor - offset;
                if (radius.IsZero)
                {
                    return WideFixed.Divide(center, _divisor);
                }
                // 最近点 = 轴上投影 + 半径 * 单位偏移。
                return WideFixed.EvaluateRoot(center * squared, radius * offset * _divisor, squared, _divisor * squared);
            }
        }

        private static Projection Project(Segment2D segment, FixedVector2 point)
        {
            var start = new WideVector(segment.Start);
            var edge = new WideVector(segment.End) - start;
            var offset = new WideVector(point) - start;
            WideFixed along = offset.Dot(edge);
            if (along.Sign <= 0)
            {
                return new Projection(offset, 1);
            }
            WideFixed lengthSquared = edge.Squared;
            if (along >= lengthSquared)
            {
                return new Projection(offset - edge, 1);
            }
            return new Projection(offset * lengthSquared - edge * along, lengthSquared);
        }

        private static Projection Project(Circle2D circle, FixedVector2 point)
        {
            return new Projection(new WideVector(point) - new WideVector(circle.Center), 1);
        }

        private static Projection Project(AABB2D box, FixedVector2 point)
        {
            return new Projection(new WideVector(point) - new WideVector(ClosestPoint(box, point)), 1);
        }
    }
}
