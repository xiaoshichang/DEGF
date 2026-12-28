using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>地图平面整数刻度。输入限制在 ±100 米，方向判定保留叉积的全部有效位。</summary>
    public readonly struct NavPoint : IEquatable<NavPoint>, IComparable<NavPoint>
    {
        public const int Scale = BattleNavigationMap.Precision;
        public const int Limit = Scale * BattleNavigationMap.HalfExtent;
        public readonly int X;
        public readonly int Y;

        public NavPoint(int x, int y)
        {
            X = x;
            Y = y;
        }

        public NavPoint(FixedVector2 p) : this(checked((int)p.X.Raw), checked((int)p.Y.Raw)) { }

        public FixedVector2 Position => new(FixedPoint.FromRaw(X), FixedPoint.FromRaw(Y));
        public bool InBounds => X >= -Limit && X <= Limit && Y >= -Limit && Y <= Limit;
        public int CompareTo(NavPoint p) => X == p.X ? Y.CompareTo(p.Y) : X.CompareTo(p.X);
        public bool Equals(NavPoint p) => X == p.X && Y == p.Y;
        public override bool Equals(object obj) => obj is NavPoint p && Equals(p);
        public override int GetHashCode() => HashCode.Combine(X, Y);
        public override string ToString() => $"({X},{Y})";

        public static long Orient(NavPoint a, NavPoint b, NavPoint c) =>
            ((long)b.X - a.X) * (c.Y - a.Y) - ((long)b.Y - a.Y) * (c.X - a.X);

        public static long Dot(NavPoint origin, NavPoint a, NavPoint b) =>
            ((long)a.X - origin.X) * (b.X - origin.X) + ((long)a.Y - origin.Y) * (b.Y - origin.Y);

        public static bool SegmentsMeet(NavPoint a, NavPoint b, NavPoint c, NavPoint d)
        {
            if (Math.Max(a.X, b.X) < Math.Min(c.X, d.X) || Math.Min(a.X, b.X) > Math.Max(c.X, d.X)
                || Math.Max(a.Y, b.Y) < Math.Min(c.Y, d.Y) || Math.Min(a.Y, b.Y) > Math.Max(c.Y, d.Y))
            {
                return false;
            }
            return Math.Sign(Orient(a, b, c)) * Math.Sign(Orient(a, b, d)) <= 0
                && Math.Sign(Orient(c, d, a)) * Math.Sign(Orient(c, d, b)) <= 0;
        }
    }
}
