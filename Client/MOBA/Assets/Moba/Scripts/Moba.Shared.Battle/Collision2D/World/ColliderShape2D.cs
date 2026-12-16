using FixedNumerics;

namespace Collision2D
{
    /// <summary>局部坐标中的查询或注册形状。线段等价于半径为零的胶囊，默认值为原点处的点。</summary>
    public readonly struct ColliderShape2D
    {
        private enum Kind : byte { Circle, Box, Capsule }

        private readonly Kind _kind;
        private readonly FixedVector2 _a;
        private readonly FixedVector2 _b;
        private readonly FixedPoint _radius;

        private ColliderShape2D(Kind kind, FixedVector2 a, FixedVector2 b, FixedPoint radius)
        {
            _kind = kind;
            _a = a;
            _b = b;
            _radius = radius;
        }

        public static ColliderShape2D CreateCircle(FixedPoint radius) => new Circle2D(FixedVector2.Zero, radius);

        public static implicit operator ColliderShape2D(Circle2D circle) =>
            new ColliderShape2D(Kind.Circle, circle.Center, circle.Center, circle.Radius);

        public static implicit operator ColliderShape2D(AABB2D box) => new ColliderShape2D(Kind.Box, box.Min, box.Max, 0);

        public static implicit operator ColliderShape2D(Segment2D segment) => new ColliderShape2D(Kind.Capsule, segment.Start, segment.End, 0);

        public static implicit operator ColliderShape2D(Capsule2D capsule) =>
            new ColliderShape2D(Kind.Capsule, capsule.Axis.Start, capsule.Axis.End, capsule.Radius);

        internal ColliderShape2D At(FixedVector2 position) => new ColliderShape2D(_kind, _a + position, _b + position, _radius);

        private Circle2D Circle => new Circle2D(_a, _radius);
        private AABB2D Box => new AABB2D(_a, _b);
        private Capsule2D Capsule => new Capsule2D(new Segment2D(_a, _b), _radius);

        internal AABB2D Bounds
        {
            get
            {
                if (_kind == Kind.Box)
                {
                    return Box;
                }
                var bounds = Geometry2D.Bounds(new Segment2D(_a, _b));
                var extent = new FixedVector2(_radius, _radius);
                return new AABB2D(bounds.Min - extent, bounds.Max + extent);
            }
        }

        internal bool Intersects(in ColliderShape2D other)
        {
            // 对称查询统一按形状种类分派，保留圆与圆的快速路径。
            if (_kind > other._kind)
            {
                return other.Intersects(this);
            }
            return (_kind, other._kind) switch
            {
                (Kind.Circle, Kind.Circle) => Geometry2D.Intersects(Circle, other.Circle),
                (Kind.Circle, Kind.Box) => Geometry2D.Intersects(Circle, other.Box),
                (Kind.Circle, Kind.Capsule) => Geometry2D.Intersects(other.Capsule, Circle),
                (Kind.Box, Kind.Box) => Geometry2D.Intersects(Box, other.Box),
                (Kind.Box, Kind.Capsule) => Geometry2D.Intersects(other.Capsule, Box),
                _ => Geometry2D.Intersects(Capsule, other.Capsule)
            };
        }

        internal bool Cast(Geometry2D.Sweep sweep, out GeometryHit2D hit, out Geometry2D.ContactTime time)
        {
            bool found = _kind switch
            {
                Kind.Circle => sweep.Against(Circle, out hit),
                Kind.Box => sweep.Against(Box, out hit),
                _ => sweep.Against(Capsule, out hit)
            };
            time = sweep.Time;
            return found;
        }
    }
}
