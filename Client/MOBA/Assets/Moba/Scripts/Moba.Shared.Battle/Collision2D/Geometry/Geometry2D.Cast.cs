using FixedNumerics;

namespace Collision2D
{
    public static partial class Geometry2D
    {
        public static bool Raycast(Segment2D ray, Circle2D target, out GeometryHit2D hit)
        {
            return new Sweep(ray).AgainstCircle(target, default, Contains(target, ray.Start), out hit);
        }

        public static bool Raycast(Segment2D ray, Segment2D target, out GeometryHit2D hit)
        {
            return new Sweep(ray).AgainstSegment(target, 0, Contains(target, ray.Start), out hit);
        }

        public static bool Raycast(Segment2D ray, Capsule2D target, out GeometryHit2D hit)
        {
            return new Sweep(ray).AgainstSegment(target.Axis, target.Radius, Contains(target, ray.Start), out hit);
        }

        public static bool Raycast(Segment2D ray, AABB2D target, out GeometryHit2D hit)
        {
            return new Sweep(ray).AgainstBox(target, Contains(target, ray.Start), out hit);
        }

        public static bool CircleCast(Circle2D circle, FixedVector2 displacement, Circle2D target, out GeometryHit2D hit)
        {
            return CircleCast(circle, displacement, target, FixedVector2.Zero, out hit);
        }

        /// <summary>两个圆在同一时间区间内匀速平移。法线从目标指向第一个圆，接触点使用世界坐标。</summary>
        public static bool CircleCast(Circle2D circle, FixedVector2 displacement, Circle2D target,
            FixedVector2 targetDisplacement, out GeometryHit2D hit)
        {
            return new Sweep(circle, displacement).AgainstCircle(target, new WideVector(targetDisplacement), Intersects(circle, target), out hit);
        }

        public static bool CircleCast(Circle2D circle, FixedVector2 displacement, Segment2D target, out GeometryHit2D hit)
        {
            return new Sweep(circle, displacement).AgainstSegment(target, 0, Intersects(target, circle), out hit);
        }

        public static bool CircleCast(Circle2D circle, FixedVector2 displacement, Capsule2D target, out GeometryHit2D hit)
        {
            return new Sweep(circle, displacement).AgainstSegment(target.Axis, target.Radius, Intersects(target, circle), out hit);
        }

        public static bool CircleCast(Circle2D circle, FixedVector2 displacement, AABB2D target, out GeometryHit2D hit)
        {
            return new Sweep(circle, displacement).AgainstBox(target, Intersects(circle, target), out hit);
        }

        // 单次查询只保留最早的候选。法线用 (base + delta * t) / divisor 表示，避免提前截断。
        internal struct Sweep
        {
            private readonly Circle2D _start;
            private readonly WideVector _motion;
            private ContactTime _time;
            private WideVector _normalBase;
            private WideVector _normalDelta;
            private WideFixed _divisor;

            public Sweep(Segment2D ray) : this()
            {
                _start = new Circle2D(ray.Start, 0);
                _motion = new WideVector(ray.End) - new WideVector(ray.Start);
            }

            public Sweep(Circle2D circle, FixedVector2 motion) : this()
            {
                _start = circle;
                _motion = new WideVector(motion);
            }

            public ContactTime Time => _time;

            public bool Against(Circle2D target, out GeometryHit2D hit) =>
                AgainstCircle(target, default, Intersects(_start, target), out hit);

            public bool Against(Capsule2D target, out GeometryHit2D hit) =>
                AgainstSegment(target.Axis, target.Radius, Intersects(target, _start), out hit);

            public bool Against(AABB2D target, out GeometryHit2D hit) =>
                AgainstBox(target, Intersects(_start, target), out hit);

            public bool AgainstCircle(Circle2D target, WideVector motion, bool initial, out GeometryHit2D hit)
            {
                if (!initial)
                {
                    CheckPoint(new WideVector(target.Center), _motion - motion, (WideFixed)_start.Radius + target.Radius);
                }
                return Finish(initial, out hit);
            }

            public bool AgainstSegment(Segment2D axis, WideFixed radius, bool initial, out GeometryHit2D hit)
            {
                if (!initial)
                {
                    var start = new WideVector(axis.Start);
                    var end = new WideVector(axis.End);
                    WideFixed combined = _start.Radius + radius;
                    if (axis.Start != axis.End)
                    {
                        CheckSide(start, end, combined);
                        CheckPoint(end, _motion, combined);
                    }
                    CheckPoint(start, _motion, combined);
                }
                return Finish(initial, out hit);
            }

            public bool AgainstBox(AABB2D box, bool initial, out GeometryHit2D hit)
            {
                if (!initial)
                {
                    // 只扩张矩形的边界会在四角产生误报。分别检测有限边和四个圆角。
                    var a = new WideVector(box.Min);
                    var c = new WideVector(box.Max);
                    var b = new WideVector(c.X, a.Y);
                    var d = new WideVector(a.X, c.Y);
                    WideFixed radius = _start.Radius;
                    CheckSide(a, b, radius);
                    CheckSide(b, c, radius);
                    CheckSide(c, d, radius);
                    CheckSide(d, a, radius);
                    CheckPoint(a, _motion, radius);
                    CheckPoint(b, _motion, radius);
                    CheckPoint(c, _motion, radius);
                    CheckPoint(d, _motion, radius);
                }
                return Finish(initial, out hit);
            }

            private bool IsEarlier(ContactTime candidate)
            {
                return candidate.InRange && (!_time.IsSet || candidate.CompareTo(_time) < 0);
            }

            private void CheckPoint(WideVector center, WideVector relativeMotion, WideFixed radius)
            {
                var offset = new WideVector(_start.Center) - center;
                WideFixed approach = -offset.Dot(relativeMotion);
                if (approach.Sign <= 0)
                {
                    return;
                }
                // 解 |offset + relativeMotion * t|^2 = radius^2，取较小的根。
                WideFixed speedSquared = relativeMotion.Squared;
                WideFixed discriminant = approach * approach - speedSquared * (offset.Squared - radius * radius);
                if (discriminant.Sign < 0)
                {
                    return;
                }
                var time = new ContactTime(approach, discriminant, speedSquared);
                if (IsEarlier(time))
                {
                    Save(time, offset, relativeMotion, radius, relativeMotion * -1);
                }
            }

            private void CheckSide(WideVector start, WideVector end, WideFixed radius)
            {
                var edge = end - start;
                var offset = new WideVector(_start.Center) - start;
                var normal = edge.Perpendicular;
                if (offset.Dot(normal).Sign < 0)
                {
                    normal *= -1;
                }
                WideFixed approach = -_motion.Dot(normal);
                if (approach.Sign <= 0)
                {
                    return;
                }
                WideFixed height = offset.Dot(normal);
                WideFixed lengthSquared = edge.Squared;
                var time = new ContactTime(height, radius * radius * lengthSquared, approach);
                if (!IsEarlier(time))
                {
                    return;
                }
                // 投影必须在线段内，超出两端的接触由端点圆检测。
                WideFixed along = offset.Dot(edge);
                WideFixed delta = _motion.Dot(edge);
                if (time.SignAt(along, delta) >= 0 && time.SignAt(lengthSquared - along, -delta) >= 0)
                {
                    Save(time, normal * height, normal * -approach, lengthSquared * radius, normal);
                }
            }

            private void Save(ContactTime time, WideVector normalBase, WideVector normalDelta, WideFixed divisor, WideVector fallback)
            {
                _time = time;
                if (divisor.IsZero)
                {
                    // 零半径线段使用迎向射线的法线；点与点相遇时使用相对运动的反方向。
                    WideFixed squared = fallback.Squared;
                    _normalBase = new WideVector(Unit(fallback.X, squared), Unit(fallback.Y, squared));
                    _normalDelta = default;
                    _divisor = 1;
                    return;
                }
                _normalBase = normalBase;
                _normalDelta = normalDelta;
                _divisor = divisor;
            }

            private static FixedPoint Unit(WideFixed component, WideFixed squared)
            {
                return WideFixed.EvaluateRoot(0, component, squared, squared);
            }

            private bool Finish(bool initial, out GeometryHit2D hit)
            {
                if (initial)
                {
                    _time = new ContactTime(0, 0, 1);
                    hit = new GeometryHit2D(FixedPoint.Zero, _start.Center, FixedVector2.Zero, true);
                    return true;
                }
                if (!_time.IsSet)
                {
                    hit = default;
                    return false;
                }
                var origin = new WideVector(_start.Center);
                WideFixed radius = _start.Radius;
                var point = _time.Evaluate(origin * _divisor - _normalBase * radius, _motion * _divisor - _normalDelta * radius, _divisor);
                var normal = _time.Evaluate(_normalBase, _normalDelta, _divisor);
                hit = new GeometryHit2D(_time.Evaluate(0, 1, 1), point, normal, false);
                return true;
            }
        }
    }
}
