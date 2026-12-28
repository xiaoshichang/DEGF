using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Clipper2Lib;
using Moba.Battle;
using Moba.Client;
using static Moba.Client.LaneShape;

namespace Moba.Editor
{
    /// <summary>Clipper2 1.5.4 仅在离线烘焙中使用。原始碰撞和净空通行区共用整数轮廓。</summary>
    internal sealed class LanePolygons
    {
        private const double ArcError = 20; // 0.002 m
        private readonly Paths64 _boundary = new();
        private readonly Paths64 _obstacles = new();
        internal readonly List<(Usage kind, NavPoint[] points)> Regions = new();
        internal NavPoint[][] Walls, Walkable;
        internal NavPoint[] Boundary;

        private static Path64 PathOf(IEnumerable<NavPoint> ring) => new(ring.Select(p => new Point64(p.X, p.Y)));

        private static int Compare(NavPoint[] a, NavPoint[] b)
        {
            for (int i = 0; i < Math.Min(a.Length, b.Length); ++i)
            {
                int diff = a[i].CompareTo(b[i]);
                if (diff != 0)
                {
                    return diff;
                }
            }
            return a.Length.CompareTo(b.Length);
        }

        internal void Quantize(List<LaneContour> contours, LaneBakeReport report)
        {
            var rings = contours.Select(c => (c.source, c.usage, points: c.Quantize())).ToList();
            rings.Sort((a, b) => a.usage == b.usage ? Compare(a.points, b.points) : a.usage.CompareTo(b.usage));
            report.Detail("rings.txt", rings.Select(c => $"{c.usage} {c.source} {string.Join(" ", c.points)}"));
            for (int i = 0; i < rings.Count; ++i)
            {
                var ring = rings[i];
                if (i > 0 && rings[i - 1].usage == ring.usage && Compare(ring.points, rings[i - 1].points) == 0)
                {
                    throw new InvalidDataException($"Duplicate contours {ring.source}, {rings[i - 1].source}.");
                }
                switch (ring.usage)
                {
                    case Usage.Boundary:
                        if (Boundary != null)
                        {
                            throw new InvalidDataException($"Multiple map boundaries at {ring.source}.");
                        }
                        Boundary = ring.points;
                        break;
                    case Usage.Wall:
                        _obstacles.Add(PathOf(ring.points));
                        break;
                    default:
                        Regions.Add((ring.usage, ring.points));
                        break;
                }
            }
            if (Boundary == null)
            {
                throw new InvalidDataException("Missing Lane boundary.");
            }
            _boundary.Add(PathOf(Boundary));
            report.Detail("boundary.txt", Boundary.Select(p => p.ToString()));
        }

        // 保留 Clipper 外环和孔洞的相反绕序，统一首顶点和轮廓顺序。
        private static NavPoint[][] Record(Paths64 paths, string name, LaneBakeReport report)
        {
            var rings = new List<NavPoint[]>();
            foreach (var path in paths)
            {
                if (path.Count < 3 || Clipper.Area(path) == 0)
                {
                    throw new InvalidDataException($"Degenerate {name} path.");
                }
                var points = path.Select(p => new NavPoint(checked((int)p.X), checked((int)p.Y))).ToArray();
                int first = Array.IndexOf(points, points.Min());
                rings.Add(points.Skip(first).Concat(points.Take(first)).ToArray());
            }
            rings.Sort(Compare);
            report.Detail(name, rings.Select(r => string.Join(" ", r)));
            return rings.ToArray();
        }

        private Paths64 _walls;

        internal void Merge(LaneBakeReport report)
        {
            report.Run(3, () =>
            {
                _walls = Clipper.Union(_obstacles, FillRule.NonZero);
                if (_walls.Count == 0 && _obstacles.Count > 0)
                {
                    throw new InvalidDataException("Empty terrain union.");
                }
                Walls = Record(_walls, "walls.txt", report);
            }, "rings.txt");
        }

        internal void Offset(int radius, LaneBakeReport report)
        {
            // 补偿弦高和两次整数取整。通行校验还会检查整条净空边。
            double distance = radius + ArcError + 2;
            report.parameters += $", Clipper2=1.5.4, radiusTicks={radius}, offsetTicks={distance}, arcErrorTicks={ArcError}";
            Paths64 inner = null, expanded = null;
            report.Run(4, () =>
            {
                inner = Clipper.InflatePaths(_boundary, -distance, JoinType.Round, EndType.Polygon, arcTolerance: ArcError);
                Record(inner, "inner.txt", report);
                if (inner.Count == 0)
                {
                    throw new InvalidDataException("Boundary collapsed.");
                }
            }, "boundary.txt", "heroes.txt");
            report.Run(5, () =>
            {
                expanded = Clipper.InflatePaths(_walls, distance, JoinType.Round, EndType.Polygon, arcTolerance: ArcError);
                Record(expanded, "expanded.txt", report);
                if (expanded.Count == 0 && _walls.Count > 0)
                {
                    throw new InvalidDataException("Empty wall offset.");
                }
            }, "walls.txt", "heroes.txt");
            report.Run(6, () =>
            {
                Walkable = Record(Clipper.Difference(inner, expanded, FillRule.NonZero), "walkable.txt", report);
                if (Walkable.Length == 0)
                {
                    throw new InvalidDataException("No walkable region.");
                }
            }, "inner.txt", "expanded.txt");
        }
    }
}
