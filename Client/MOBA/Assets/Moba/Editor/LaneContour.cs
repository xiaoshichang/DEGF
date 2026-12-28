using System;
using System.Collections.Generic;
using System.IO;
using Moba.Battle;
using Moba.Client;
using UnityEngine;
using static Moba.Client.LaneShape;

namespace Moba.Editor
{
    /// <summary>提取和量化分开，便于烘焙报告记录实际输入和每个轮廓的来源。</summary>
    [Serializable]
    internal sealed class LaneContour
    {
        public string source;
        public Usage usage;
        public Dressing style;
        public Matrix4x4 transform;
        public Vector2[] vertices;
        public const float CurveError = 0.005f;

        public static List<LaneContour> Collect(Transform root)
        {
            var list = new List<LaneContour>();
            if (root.GetComponentInChildren<BoxCollider>())
            {
                throw new InvalidDataException("Use LaneShape for terrain under /Regions.");
            }
            foreach (var shape in root.GetComponentsInChildren<LaneShape>())
            {
                foreach (var ring in Extract(shape))
                {
                    ring.style = shape.Style;
                    list.Add(ring);
                }
            }
            return list;
        }

        private static string PathOf(Transform t) => (t.parent == null ? "" : PathOf(t.parent)) + $"/{t.name}[{t.GetSiblingIndex()}]";

        private static Vector2[] Rectangle(Vector2 size) => new Vector2[]
        {
            new(-size.x / 2, -size.y / 2), new(size.x / 2, -size.y / 2),
            new(size.x / 2, size.y / 2), new(-size.x / 2, size.y / 2)
        };

        private static LaneContour Project(Transform t, Usage kind, Vector2[] points)
        {
            var coords = new Vector2[points.Length];
            for (int i = 0; i < points.Length; ++i)
            {
                var p = t.TransformPoint(new Vector3(points[i].x, 0, points[i].y));
                coords[i] = new Vector2(p.x, p.z);
            }
            return new LaneContour { source = PathOf(t), usage = kind, vertices = coords, transform = t.localToWorldMatrix };
        }

        // 用外接正多边形包住圆形。局部非均匀缩放和父节点变换也计入世界误差上限。
        private static Vector2[] Disc(Transform t, Vector2 center, float radius)
        {
            float bound = radius * (t.TransformVector(Vector3.right).magnitude + t.TransformVector(Vector3.forward).magnitude);
            int count = Mathf.Max(12, Mathf.CeilToInt(Mathf.PI / Mathf.Acos(bound / (bound + CurveError))));
            if (count > 4096)
            {
                throw new InvalidDataException($"Curve exceeds map precision at {PathOf(t)}");
            }
            float r = radius / Mathf.Cos(Mathf.PI / count);
            var points = new Vector2[count];
            for (int i = 0; i < count; ++i)
            {
                float angle = 2 * Mathf.PI * i / count;
                points[i] = center + r * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
            return points;
        }

        public static IEnumerable<LaneContour> Extract(LaneShape shape)
        {
            var t = shape.transform;
            var points = shape.Points;
            switch (shape.Shape)
            {
                case Form.Rectangle when shape.Size.x > 0 && shape.Size.y > 0:
                    yield return Project(t, shape.Kind, Rectangle(shape.Size));
                    break;
                case Form.Circle when shape.Radius > 0:
                    yield return Project(t, shape.Kind, Disc(t, Vector2.zero, shape.Radius));
                    break;
                case Form.Polygon when points.Length >= 3:
                    yield return Project(t, shape.Kind, points);
                    break;
                case Form.Polyline when points.Length >= 2 && shape.Width > 0 && shape.Kind == Usage.Wall:
                    float r = shape.Width / 2;
                    for (int i = 0; i < points.Length; ++i)
                    {
                        yield return Project(t, shape.Kind, Disc(t, points[i], r));
                        if (i == 0)
                        {
                            continue;
                        }
                        Vector2 a = points[i - 1], b = points[i], n = Vector2.Perpendicular(b - a).normalized * r;
                        yield return Project(t, shape.Kind, new[] { a + n, a - n, b - n, b + n });
                    }
                    break;
                default:
                    throw new InvalidDataException($"Invalid {shape.Shape} dimensions, kind or vertex count at {PathOf(t)}.");
            }
        }

        public NavPoint[] Quantize()
        {
            int count = vertices.Length;
            var points = new NavPoint[count];
            for (int i = 0; i < count; ++i)
            {
                var v = vertices[i];
                if (!(Math.Abs(v.x) <= BattleNavigationMap.HalfExtent && Math.Abs(v.y) <= BattleNavigationMap.HalfExtent))
                {
                    throw new InvalidDataException($"{source} vertex {i} {v} out of bounds.");
                }
                points[i] = new NavPoint(Tick(v.x), Tick(v.y));
            }
            long area = 0;
            int first = 0;
            for (int i = 0; i < count; ++i)
            {
                var a = points[i];
                var b = points[(i + 1) % count];
                var c = points[(i + 2) % count];
                if (a.Equals(b) || (NavPoint.Orient(a, b, c) == 0 && NavPoint.Dot(b, a, c) > 0))
                {
                    throw new InvalidDataException($"{source} collapsed or folded edge {i} {a} - {b}.");
                }
                for (int j = i + 2; j < count; ++j)
                {
                    if (i == 0 && j == count - 1)
                    {
                        continue;
                    }
                    if (NavPoint.SegmentsMeet(a, b, points[j], points[(j + 1) % count]))
                    {
                        throw new InvalidDataException($"{source} edges {i} and {j} intersect after quantization.");
                    }
                }
                area += NavPoint.Orient(default, a, b);
                if (a.CompareTo(points[first]) < 0)
                {
                    first = i;
                }
            }
            if (area == 0)
            {
                throw new InvalidDataException($"{source} has zero area.");
            }
            var ordered = new NavPoint[count];
            for (int i = 0; i < count; ++i)
            {
                ordered[i] = points[(first + (area > 0 ? i : -i) + count) % count];
            }
            return ordered;
        }

        private static int Tick(float value) => (int)Math.Round((double)value * NavPoint.Scale, MidpointRounding.AwayFromZero);
    }
}
