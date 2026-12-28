using System;
using System.IO;
using FixedNumerics;
using static Moba.Battle.NavMeshData;

namespace Moba.Battle
{
    public readonly struct NavMeshHit
    {
        public readonly int Edge, OtherEdge;
        public readonly NavPoint Position;
        public readonly FixedPoint Fraction;
        public readonly FixedVector2 Normal;

        internal NavMeshHit(NavMeshData mesh, int edge, int otherEdge, NavPoint position, long numerator, long denominator)
        {
            Edge = edge;
            OtherEdge = otherEdge;
            Position = position;
            Fraction = FixedPoint.FromRatio(numerator, denominator);
            var tangent = mesh.Vertex(Next(edge)).Position - mesh.Vertex(edge).Position;
            Normal = new FixedVector2(-tangent.Y, tangent.X).Normalized;
        }
    }

    /// <summary>只读、无工作区的点和线段查询。寻路半径已经体现在净空边上。</summary>
    public sealed class NavMeshQuery
    {
        private readonly NavMeshData _mesh;

        public NavMeshQuery(NavMeshData mesh) => _mesh = mesh;

        public bool CanStand(NavPoint p) => _mesh.FindTriangle(p) >= 0;

        public bool CanMove(NavPoint start, NavPoint end)
        {
            int triangle = _mesh.FindTriangle(start);
            return triangle >= 0 && Walk(start, end, triangle, out _, out _, out _, out _);
        }

        // 逐面找出最早离开当前三角形的时刻。地图范围内叉积至多 8e12，两个叉积的乘积可由 decimal 精确表示。
        private bool Walk(NavPoint start, NavPoint end, int triangle, out int edge, out int other, out long num, out long den)
        {
            other = -1;
            for (int steps = 0; steps <= _mesh.TriangleCount; ++steps)
            {
                edge = -1;
                num = den = 1;
                for (int e = triangle * 3; e < triangle * 3 + 3; e++)
                {
                    var a = _mesh.Vertex(e);
                    var b = _mesh.Vertex(Next(e));
                    long to = NavPoint.Orient(a, b, end);
                    if (to >= 0)
                    {
                        continue;
                    }
                    long from = NavPoint.Orient(a, b, start);
                    if (from < 0)
                    {
                        throw new InvalidDataException($"Invalid navigation crossing at edge {e}.");
                    }
                    if ((decimal)from * den >= (decimal)num * (from - to))
                    {
                        continue;
                    }
                    num = from;
                    den = from - to;
                    edge = e;
                }
                if (edge < 0)
                {
                    if (!_mesh.IsPinch(end))
                    {
                        return true;
                    }
                    // 恰好走到零宽接缝时同样按接触处理，由 Snap 取入射侧的合法刻度。
                    for (int e = triangle * 3; e < triangle * 3 + 3; ++e)
                    {
                        if (_mesh.Vertex(e).Equals(end))
                        {
                            edge = e;
                            other = Next(Next(e));
                            return false;
                        }
                    }
                    throw new InvalidDataException($"Missing contact vertex {end}.");
                }
                int corner = OnRay(edge) ? edge : OnRay(Next(edge)) ? Next(edge) : -1;
                if (corner >= 0)
                {
                    // 只沿共边可达的三角扇找出口，不能穿过仅共顶点的零宽通道。
                    triangle = FollowFan(corner, end, true, out edge);
                    if (triangle < 0)
                    {
                        triangle = FollowFan(corner, end, false, out other);
                    }
                    if (triangle < 0)
                    {
                        if (edge > other)
                        {
                            (edge, other) = (other, edge);
                        }
                        return false;
                    }
                    other = -1;
                }
                else
                {
                    int next = _mesh.Across(edge);
                    if (next < 0)
                    {
                        return false;
                    }
                    triangle = next / 3;
                }
            }
            throw new InvalidDataException("Navigation walk exceeded the number of faces.");

            bool OnRay(int e)
            {
                var p = _mesh.Vertex(e);
                return NavPoint.Orient(start, end, p) == 0 && NavPoint.Dot(p, start, end) <= 0;
            }
        }

        private int FollowFan(int start, NavPoint end, bool clockwise, out int wall)
        {
            int corner = start;
            var pivot = _mesh.Vertex(start);
            do
            {
                wall = clockwise ? corner : Next(Next(corner));
                int shared = _mesh.Across(wall);
                if (shared < 0)
                {
                    return -1;
                }
                corner = clockwise ? Next(shared) : shared;
                if (NavPoint.Orient(pivot, _mesh.Vertex(Next(corner)), end) >= 0
                    && NavPoint.Orient(_mesh.Vertex(Next(Next(corner))), pivot, end) >= 0)
                {
                    return corner / 3;
                }
            }
            while (corner != start);
            throw new InvalidDataException($"No outgoing face at interior vertex {pivot}.");
        }

        // 在整数刻度上取最近点，投影前不把 t 截断成 FixedPoint。
        private static NavPoint Along(NavPoint a, NavPoint b, long numerator, long denominator)
        {
            int Component(int x, int y) => x + (int)decimal.Round((decimal)(y - x) * numerator / denominator, 0, MidpointRounding.AwayFromZero);
            return new NavPoint(Component(a.X, b.X), Component(a.Y, b.Y));
        }

        public NavPoint ProjectPoint(NavPoint target, int region)
        {
            if (_mesh.FindTriangle(target, region) >= 0)
            {
                return target;
            }
            long best = long.MaxValue;
            NavPoint result = default;
            for (int i = 0; i < _mesh.BoundaryCount; ++i)
            {
                int edge = _mesh.Boundary(i);
                if (_mesh.Region(edge / 3) != region)
                {
                    continue;
                }
                var a = _mesh.Vertex(edge);
                var b = _mesh.Vertex(Next(edge));
                long length = NavPoint.Dot(a, b, b);
                long dot = NavPoint.Dot(a, b, target);
                var p = dot <= 0 ? a : dot >= length ? b : Along(a, b, dot, length);
                if (NavPoint.Dot(target, p, p) > best)
                {
                    continue;
                }
                if (_mesh.FindTriangle(p, region) >= 0)
                {
                    Consider(p);
                }
                else
                {
                    for (int x = -1; x <= 1; ++x)
                    {
                        for (int y = -1; y <= 1; ++y)
                        {
                            var q = new NavPoint(p.X + x, p.Y + y);
                            if (_mesh.FindTriangle(q, region) >= 0)
                            {
                                Consider(q);
                            }
                        }
                    }
                    Consider(a);
                    Consider(b);
                }
            }
            if (best == long.MaxValue)
            {
                throw new InvalidDataException($"Unknown navigation region {region}.");
            }
            return result;

            void Consider(NavPoint p)
            {
                if (_mesh.IsPinch(p))
                {
                    return;
                }
                long distance = NavPoint.Dot(target, p, p);
                if (distance >= best)
                {
                    return;
                }
                best = distance;
                result = p;
            }
        }

        public bool TraceSegment(NavPoint start, NavPoint end, out NavMeshHit hit)
        {
            int triangle = _mesh.FindTriangle(start);
            if (triangle < 0)
            {
                throw new ArgumentException($"Invalid navigation origin {start}.");
            }
            if (Walk(start, end, triangle, out int edge, out int other, out long num, out long den))
            {
                hit = default;
                return true;
            }
            var contact = Along(start, end, num, den);
            hit = new NavMeshHit(_mesh, edge, other, Snap(start, contact), num, den);
            return false;
        }

        // 斜边交点或插值点量化后可能落在墙内。只允许相邻刻度的合法落点。
        internal NavPoint Snap(NavPoint start, NavPoint point)
        {
            if (CanMove(start, point))
            {
                return point;
            }
            var best = start;
            long distance = NavPoint.Dot(point, best, best);
            for (int x = -1; x <= 1; ++x)
            {
                for (int y = -1; y <= 1; ++y)
                {
                    var p = new NavPoint(point.X + x, point.Y + y);
                    long d = NavPoint.Dot(point, p, p);
                    if (d < distance && CanMove(start, p))
                    {
                        best = p;
                        distance = d;
                    }
                }
            }
            return best;
        }

        public NavPoint MoveAndSlide(NavPoint start, NavPoint end)
        {
            if (TraceSegment(start, end, out var hit))
            {
                return end;
            }
            var best = hit.Position;
            long remaining = NavPoint.Dot(end, best, best);
            if (remaining == 0)
            {
                return best;
            }
            Slide(hit.Edge);
            if (hit.OtherEdge >= 0)
            {
                Slide(hit.OtherEdge);
            }
            return best;

            void Slide(int edge)
            {
                var a = _mesh.Vertex(edge);
                var b = _mesh.Vertex(Next(edge));
                var p = hit.Position;
                long dot = (long)(b.X - a.X) * (end.X - p.X) + (long)(b.Y - a.Y) * (end.Y - p.Y);
                if (dot == 0)
                {
                    return;
                }
                var along = new NavPoint(p.X + b.X - a.X, p.Y + b.Y - a.Y);
                var candidate = Along(p, along, dot, NavPoint.Dot(a, b, b));
                var snapped = Snap(p, candidate);
                if (!snapped.Equals(p))
                {
                    candidate = snapped;
                }
                else if (!TraceSegment(p, candidate, out var second))
                {
                    candidate = second.Position;
                }
                long cost = NavPoint.Dot(end, candidate, candidate);
                if (cost >= remaining || !CanMove(start, candidate))
                {
                    return;
                }
                remaining = cost;
                best = candidate;
            }
        }
    }
}
