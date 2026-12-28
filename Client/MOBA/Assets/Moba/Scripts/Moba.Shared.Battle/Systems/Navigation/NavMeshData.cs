using System;
using System.Collections.Generic;
using System.IO;

namespace Moba.Battle
{
    /// <summary>逆时针三角网。边号 = 三角形编号 × 3 + 边序号。相邻边互指，边界为 -1。</summary>
    public sealed partial class NavMeshData
    {
        internal const int CellWidth = 4 * NavPoint.Scale;
        internal const int Columns = NavPoint.Limit * 2 / CellWidth;
        internal readonly NavPoint[] Points;
        internal readonly int[] Indices, Opposite, Regions, Edges, Offsets, Candidates;
        private readonly HashSet<NavPoint> _pinches = new();
        internal bool IsPinch(NavPoint p) => _pinches.Count != 0 && _pinches.Contains(p);

        public int RadiusTicks { get; }
        public int TriangleCount => Regions.Length;
        public int BoundaryCount => Edges.Length;
        public static int Next(int edge) => edge % 3 == 2 ? edge - 2 : edge + 1;
        public NavPoint Vertex(int edge) => Points[Indices[edge]];
        public int Across(int edge) => Opposite[edge];
        public int Region(int triangle) => Regions[triangle];
        public int Boundary(int index) => Edges[index];

        internal static int Cell(int coordinate) => Math.Min((coordinate + NavPoint.Limit) / CellWidth, Columns - 1);

        private NavMeshData(int radiusTicks, NavPoint[] points, int[] indices, int[] opposite, int[] regions, int[] edges, int[] offsets, int[] candidates)
        {
            RadiusTicks = radiusTicks;
            Points = points;
            Indices = indices;
            Opposite = opposite;
            Regions = regions;
            Edges = edges;
            Offsets = offsets;
            Candidates = candidates;

            // 每个正常边界顶点只有一条出边。共点的两个扇区无法用坐标区分，不能把该点当落脚点。
            var outgoing = new HashSet<NavPoint>();
            foreach (int edge in edges)
            {
                if (!outgoing.Add(Vertex(edge)))
                {
                    _pinches.Add(Vertex(edge));
                }
            }
        }

        internal static NavMeshData Load(int radius, NavPoint[] points, int[] indices, int[] opposite, int[] regions,
            int[] edges, int[] offsets, int[] candidates)
        {
            int count = regions.Length;
            if (count == 0 || indices.Length != count * 3 || indices.Length != opposite.Length
                || offsets.Length != Columns * Columns + 1 || offsets[0] != 0 || offsets[^1] != candidates.Length)
            {
                throw new InvalidDataException("Invalid navigation array lengths.");
            }
            int wall = 0;
            for (int i = 0; i < indices.Length; ++i)
            {
                int neighbor = opposite[i];
                if (indices[i] < 0 || indices[i] >= points.Length || regions[i / 3] < 0 || regions[i / 3] >= count)
                {
                    throw new InvalidDataException($"Invalid triangle reference at edge {i}.");
                }
                if (neighbor == -1)
                {
                    if (wall >= edges.Length || edges[wall++] != i)
                    {
                        throw new InvalidDataException("Invalid boundary list.");
                    }
                }
                else if (neighbor < 0 || neighbor >= indices.Length || opposite[neighbor] != i || regions[neighbor / 3] != regions[i / 3]
                    || indices[i] != indices[Next(neighbor)] || indices[Next(i)] != indices[neighbor])
                {
                    throw new InvalidDataException($"Asymmetric adjacency {i} / {neighbor}.");
                }
            }
            if (wall != edges.Length)
            {
                throw new InvalidDataException("Extra boundary edges.");
            }
            for (int i = 0; i < indices.Length; i += 3)
            {
                if (NavPoint.Orient(points[indices[i]], points[indices[i + 1]], points[indices[i + 2]]) <= 0)
                {
                    throw new InvalidDataException($"Invalid triangle winding at {i / 3}.");
                }
            }
            for (int i = 1; i < offsets.Length; ++i)
            {
                if (offsets[i] < offsets[i - 1])
                {
                    throw new InvalidDataException("Invalid spatial offset.");
                }
            }
            foreach (int triangle in candidates)
            {
                if (triangle < 0 || triangle >= count)
                {
                    throw new InvalidDataException("Invalid spatial candidate.");
                }
            }
            return new NavMeshData(radius, points, indices, opposite, regions, edges, offsets, candidates);
        }

        public static NavMeshData Build(int radiusTicks, NavPoint[] points, int[] indices, int[] constraints)
        {
            if (points.Length < 3 || indices.Length < 3 || indices.Length % 3 != 0)
            {
                throw new InvalidDataException("Invalid navigation triangles.");
            }
            var pending = new Dictionary<(int, int), int>();
            var opposite = new int[indices.Length];
            var regions = new int[indices.Length / 3];
            Array.Fill(opposite, -1);
            Array.Fill(regions, -1);

            for (int edge = 0; edge < indices.Length; ++edge)
            {
                int a = indices[edge], b = indices[Next(edge)];
                if (edge % 3 == 0 && NavPoint.Orient(points[a], points[b], points[indices[edge + 2]]) <= 0)
                {
                    throw new InvalidDataException($"Degenerate or clockwise triangle {edge / 3}.");
                }
                var key = (Math.Min(a, b), Math.Max(a, b));
                if (pending.TryGetValue(key, out int other))
                {
                    if (opposite[other] >= 0 || indices[other] != b)
                    {
                        throw new InvalidDataException($"Invalid shared edge {a}-{b}.");
                    }
                    opposite[other] = edge;
                    opposite[edge] = other;
                }
                else
                {
                    pending.Add(key, edge);
                }
            }

            var walls = new List<int>();
            for (int i = 0; i < opposite.Length; ++i)
            {
                if (opposite[i] < 0)
                {
                    walls.Add(i);
                }
            }
            var remaining = new HashSet<int>(walls);
            for (int i = 0; i < constraints.Length; i += 2)
            {
                int a = constraints[i], b = constraints[i + 1];
                if (!pending.TryGetValue((Math.Min(a, b), Math.Max(a, b)), out int edge) || !remaining.Remove(edge) || indices[edge] != a)
                {
                    throw new InvalidDataException($"Missing, duplicate or reversed constraint {a}-{b}.");
                }
            }
            if (remaining.Count != 0)
            {
                throw new InvalidDataException("Unexpected open edges in the triangulation.");
            }

            var queue = new Queue<int>();
            int component = 0;
            for (int root = 0; root < regions.Length; ++root)
            {
                if (regions[root] != -1)
                {
                    continue;
                }
                regions[root] = component;
                queue.Enqueue(root);
                while (queue.Count > 0)
                {
                    int edge = queue.Dequeue() * 3;
                    for (int j = edge; j < edge + 3; ++j)
                    {
                        if (opposite[j] < 0)
                        {
                            continue;
                        }
                        int neighbor = opposite[j] / 3;
                        if (regions[neighbor] != -1)
                        {
                            continue;
                        }
                        regions[neighbor] = component;
                        queue.Enqueue(neighbor);
                    }
                }
                component++;
            }

            // 每格只保存包围盒覆盖的候选三角形。真正的通行边界由顶点定义。
            var bins = new List<int>[Columns * Columns];
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = points[indices[i]];
                var b = points[indices[i + 1]];
                var c = points[indices[i + 2]];
                int left = Cell(Math.Min(a.X, Math.Min(b.X, c.X))), right = Cell(Math.Max(a.X, Math.Max(b.X, c.X)));
                int bottom = Cell(Math.Min(a.Y, Math.Min(b.Y, c.Y))), top = Cell(Math.Max(a.Y, Math.Max(b.Y, c.Y)));
                for (int y = bottom; y <= top; ++y)
                {
                    for (int x = left; x <= right; ++x)
                    {
                        (bins[y * Columns + x] ??= new List<int>()).Add(i / 3);
                    }
                }
            }
            var offsets = new int[bins.Length + 1];
            var candidates = new List<int>();
            for (int i = 0; i < bins.Length; ++i)
            {
                if (bins[i] != null)
                {
                    candidates.AddRange(bins[i]);
                }
                offsets[i + 1] = candidates.Count;
            }
            return new NavMeshData(radiusTicks, (NavPoint[])points.Clone(), (int[])indices.Clone(), opposite, regions,
                walls.ToArray(), offsets, candidates.ToArray());
        }

        public IEnumerable<string> DescribeIndex()
        {
            for (int i = 0; i < Offsets.Length - 1; ++i)
            {
                if (Offsets[i + 1] == Offsets[i])
                {
                    continue;
                }
                yield return $"{i % Columns},{i / Columns}: " + string.Join(",", new ArraySegment<int>(Candidates, Offsets[i], Offsets[i + 1] - Offsets[i]));
            }
        }

        public int FindTriangle(NavPoint p, int region = -1)
        {
            if (!p.InBounds || IsPinch(p))
            {
                return -1;
            }
            int cell = Cell(p.Y) * Columns + Cell(p.X);
            for (int i = Offsets[cell]; i < Offsets[cell + 1]; ++i)
            {
                int triangle = Candidates[i];
                if (region >= 0 && Regions[triangle] != region)
                {
                    continue;
                }
                int edge = triangle * 3;
                var a = Vertex(edge);
                var b = Vertex(edge + 1);
                var c = Vertex(edge + 2);
                if (NavPoint.Orient(a, b, p) >= 0 && NavPoint.Orient(b, c, p) >= 0 && NavPoint.Orient(c, a, p) >= 0)
                {
                    return triangle;
                }
            }
            return -1;
        }
    }
}
