using FixedNumerics;

namespace Collision2D
{
    public static partial class Geometry2D
    {
        public static bool Contains(AABB2D box, FixedVector2 point)
        {
            return point.X >= box.Min.X && point.X <= box.Max.X && point.Y >= box.Min.Y && point.Y <= box.Max.Y;
        }

        public static bool Contains(Circle2D circle, FixedVector2 point) => FixedVector2.WithinDistance(circle.Center, point, circle.Radius);
        public static bool Contains(Segment2D segment, FixedVector2 point) => Project(segment, point).Within(0);
        public static bool Contains(Capsule2D capsule, FixedVector2 point) => Project(capsule.Axis, point).Within(capsule.Radius);

        public static FixedVector2 ClosestPoint(AABB2D box, FixedVector2 point)
        {
            return new FixedVector2(FixedMath.Clamp(point.X, box.Min.X, box.Max.X), FixedMath.Clamp(point.Y, box.Min.Y, box.Max.Y));
        }

        public static FixedVector2 ClosestPoint(Segment2D segment, FixedVector2 point) => Project(segment, point).Closest(point, 0);
        public static FixedVector2 ClosestPoint(Circle2D circle, FixedVector2 point) => Project(circle, point).Closest(point, circle.Radius);
        public static FixedVector2 ClosestPoint(Capsule2D capsule, FixedVector2 point) => Project(capsule.Axis, point).Closest(point, capsule.Radius);

        public static FixedPoint Distance(Segment2D segment, FixedVector2 point) => Project(segment, point).Distance(0, false);
        public static FixedPoint Distance(AABB2D box, FixedVector2 point) => Project(box, point).Distance(0, false);
        public static FixedPoint Distance(Circle2D circle, FixedVector2 point) => Project(circle, point).Distance(circle.Radius, false);
        public static FixedPoint Distance(Capsule2D capsule, FixedVector2 point) => Project(capsule.Axis, point).Distance(capsule.Radius, false);

        public static FixedPoint DistanceSquared(Segment2D segment, FixedVector2 point) => Project(segment, point).Distance(0, true);
        public static FixedPoint DistanceSquared(AABB2D box, FixedVector2 point) => Project(box, point).Distance(0, true);
        public static FixedPoint DistanceSquared(Circle2D circle, FixedVector2 point) => Project(circle, point).Distance(circle.Radius, true);
        public static FixedPoint DistanceSquared(Capsule2D capsule, FixedVector2 point) => Project(capsule.Axis, point).Distance(capsule.Radius, true);

        public static bool Intersects(AABB2D a, AABB2D b)
        {
            return a.Min.X <= b.Max.X && b.Min.X <= a.Max.X && a.Min.Y <= b.Max.Y && b.Min.Y <= a.Max.Y;
        }

        public static bool Intersects(Circle2D a, Circle2D b) => FixedVector2.WithinDistance(a.Center, b.Center, a.Radius, b.Radius);
        public static bool Intersects(Circle2D circle, AABB2D box) => Contains(circle, ClosestPoint(box, circle.Center));
        public static bool Intersects(Segment2D segment, Circle2D circle) => Project(segment, circle.Center).Within(circle.Radius);

        public static bool Intersects(Capsule2D capsule, Circle2D circle)
        {
            return Project(capsule.Axis, circle.Center).Within((WideFixed)capsule.Radius + circle.Radius);
        }

        public static bool Intersects(Segment2D a, Segment2D b)
        {
            // 包围盒排除共线但不相交的情况，也适用于退化为点的线段。
            if (!Intersects(Bounds(a), Bounds(b)))
            {
                return false;
            }
            var a0 = new WideVector(a.Start);
            var b0 = new WideVector(b.Start);
            var a1 = new WideVector(a.End);
            var b1 = new WideVector(b.End);
            return Straddles(a1 - a0, b0 - a0, b1 - a0) && Straddles(b1 - b0, a0 - b0, a1 - b0);
        }

        public static bool Intersects(Segment2D segment, AABB2D box)
        {
            if (!Intersects(Bounds(segment), box))
            {
                return false;
            }
            // X 和 Y 轴已重叠，再检查线段法线上的投影区间。
            var start = new WideVector(segment.Start);
            var normal = (new WideVector(segment.End) - start).Perpendicular;
            var min = new WideVector(box.Min);
            var max = new WideVector(box.Max);
            var size = max - min;
            var projection = normal.Dot(min + max - start * 2);
            return WideFixed.Abs(projection) <= WideFixed.Abs(normal.X) * size.X + WideFixed.Abs(normal.Y) * size.Y;
        }

        public static bool Intersects(Capsule2D capsule, Segment2D segment) => Within(capsule.Axis, segment, capsule.Radius);

        public static bool Intersects(Capsule2D a, Capsule2D b) => Within(a.Axis, b.Axis, (WideFixed)a.Radius + b.Radius);

        public static bool Intersects(Capsule2D capsule, AABB2D box)
        {
            var axis = capsule.Axis;
            WideFixed radius = capsule.Radius;
            return Intersects(axis, box) || Project(box, axis.Start).Within(radius) || Project(box, axis.End).Within(radius)
                || Project(axis, box.Min).Within(radius) || Project(axis, box.Max).Within(radius)
                || Project(axis, new FixedVector2(box.Min.X, box.Max.Y)).Within(radius)
                || Project(axis, new FixedVector2(box.Max.X, box.Min.Y)).Within(radius);
        }

        private static bool Within(Segment2D a, Segment2D b, WideFixed radius)
        {
            // 两线段不相交时，最短距离必能由其中一个端点到另一线段取得。
            return Intersects(a, b) || Project(a, b.Start).Within(radius) || Project(a, b.End).Within(radius)
                || Project(b, a.Start).Within(radius) || Project(b, a.End).Within(radius);
        }

        private static bool Straddles(WideVector direction, WideVector a, WideVector b)
        {
            return direction.Cross(a).Sign * direction.Cross(b).Sign <= 0;
        }

        internal static AABB2D Bounds(Segment2D segment)
        {
            var a = segment.Start;
            var b = segment.End;
            return new AABB2D(new FixedVector2(FixedMath.Min(a.X, b.X), FixedMath.Min(a.Y, b.Y)),
                new FixedVector2(FixedMath.Max(a.X, b.X), FixedMath.Max(a.Y, b.Y)));
        }
    }
}
