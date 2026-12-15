using System;
using FixedNumerics;

namespace Collision2D
{
    public readonly struct Circle2D
    {
        public Circle2D(FixedVector2 center, FixedPoint radius)
        {
            if (radius < FixedPoint.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(radius));
            }
            Center = center;
            Radius = radius;
        }

        public FixedVector2 Center { get; }
        public FixedPoint Radius { get; }
    }

    /// <summary>包含两个端点的有限线段。端点重合时表示一个点。</summary>
    public readonly struct Segment2D
    {
        public Segment2D(FixedVector2 start, FixedVector2 end)
        {
            Start = start;
            End = end;
        }

        public FixedVector2 Start { get; }
        public FixedVector2 End { get; }
    }

    public readonly struct AABB2D
    {
        public AABB2D(FixedVector2 min, FixedVector2 max)
        {
            if (min.X > max.X || min.Y > max.Y)
            {
                throw new ArgumentException("Minimum must not exceed maximum on either axis.", nameof(min));
            }
            Min = min;
            Max = max;
        }

        public FixedVector2 Min { get; }
        public FixedVector2 Max { get; }
    }

    /// <summary>沿闭线段扫过半径相同的圆形成的区域。</summary>
    public readonly struct Capsule2D
    {
        public Capsule2D(Segment2D axis, FixedPoint radius)
        {
            if (radius < FixedPoint.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(radius));
            }
            Axis = axis;
            Radius = radius;
        }

        public Segment2D Axis { get; }
        public FixedPoint Radius { get; }
    }

    /// <summary>一次有限位移的首次接触。起点已接触时 Point 为起始中心，Normal 为零。</summary>
    public readonly struct GeometryHit2D
    {
        internal GeometryHit2D(FixedPoint fraction, FixedVector2 point, FixedVector2 normal, bool initialOverlap)
        {
            Fraction = fraction;
            Point = point;
            Normal = normal;
            InitialOverlap = initialOverlap;
        }

        public FixedPoint Fraction { get; }
        public FixedVector2 Point { get; }
        public FixedVector2 Normal { get; }
        public bool InitialOverlap { get; }
    }
}
