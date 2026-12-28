using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Moba.Battle;

namespace Moba.Editor
{
    internal static class LaneTriangulation
    {
        // 导航、地面阴影和编辑器高亮共用约束环剖分，保留凹角和孔洞。
        internal static int[] Triangulate(NavPoint[][] rings, out NavPoint[] vertices, out int[] constraints,
            LaneBakeReport report = null)
        {
            vertices = rings.SelectMany(r => r).Distinct().OrderBy(p => p).ToArray();
            var ids = vertices.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => x.i);
            var edges = new List<int>();
            long polygonArea = 0;
            foreach (var ring in rings)
            {
                for (int i = 0; i < ring.Length; ++i)
                {
                    var a = ring[i];
                    var b = ring[(i + 1) % ring.Length];
                    edges.Add(ids[a]);
                    edges.Add(ids[b]);
                    polygonArea += NavPoint.Orient(default, a, b);
                }
            }
            constraints = edges.ToArray();
            report?.Detail("vertices.txt", vertices.Select((p, i) => $"{i}: {p}"));
            report?.Detail("constraints.txt", Pairs(edges));
            var indices = FPConstrainedDelaunay.Triangulate(vertices.Select(p => (long)p.X).ToArray(),
                vertices.Select(p => (long)p.Y).ToArray(), constraints);
            report?.Detail("triangles.txt", Enumerable.Range(0, indices.Length / 3)
                .Select(i => $"{i}: {indices[i * 3]} {indices[i * 3 + 1]} {indices[i * 3 + 2]}"));
            long area = 0;
            for (int i = 0; i < indices.Length; i += 3)
            {
                area += NavPoint.Orient(vertices[indices[i]], vertices[indices[i + 1]], vertices[indices[i + 2]]);
            }
            if (area != polygonArea)
            {
                throw new InvalidDataException($"Doubled area mismatch {area} vs {polygonArea}.");
            }
            return indices;
        }

        internal static NavMeshData Build(int radius, NavPoint[][] rings, LaneBakeReport report)
        {
            report.parameters += ", Klotho=9f6ebdd";
            NavPoint[] vertices = null;
            int[] indices = null, constraints = null;
            report.Run(7, () => indices = Triangulate(rings, out vertices, out constraints, report), "walkable.txt");
            NavMeshData mesh = null;
            report.Run(8, () =>
            {
                mesh = NavMeshData.Build(radius, vertices, indices, constraints);
                report.Detail("topology.txt", Enumerable.Range(0, mesh.TriangleCount).Select(i =>
                    $"{i}: region={mesh.Region(i)} oppositeEdges={mesh.Across(i * 3)},{mesh.Across(i * 3 + 1)},{mesh.Across(i * 3 + 2)}"));
                report.Detail("edges.txt", Enumerable.Range(0, mesh.BoundaryCount).Select(i => mesh.Boundary(i).ToString()));
                report.Detail("index.txt", mesh.DescribeIndex());
            }, "vertices.txt", "constraints.txt", "triangles.txt");
            return mesh;
        }

        private static IEnumerable<string> Pairs(List<int> edges)
        {
            for (int i = 0; i < edges.Count; i += 2)
            {
                yield return $"{edges[i]} {edges[i + 1]}";
            }
        }
    }
}
