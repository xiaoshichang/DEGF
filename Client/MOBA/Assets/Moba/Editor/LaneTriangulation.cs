using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Moba.Battle;

namespace Moba.Editor
{
    internal static class LaneTriangulation
    {
        internal static NavMeshData Build(NavPoint[][] rings, LaneBakeReport report)
        {
            report.parameters += ", Klotho=9f6ebdd";
            NavPoint[] vertices = null;
            int[] indices = null;
            var constraints = new List<int>();
            report.Run(7, () =>
            {
                vertices = rings.SelectMany(r => r).Distinct().OrderBy(p => p).ToArray();
                var ids = new Dictionary<NavPoint, int>();
                for (int i = 0; i < vertices.Length; ++i) ids.Add(vertices[i], i);
                long polygonArea = 0;
                foreach (var ring in rings)
                {
                    for (int i = 0; i < ring.Length; ++i)
                    {
                        var a = ring[i];
                        var b = ring[(i + 1) % ring.Length];
                        constraints.Add(ids[a]);
                        constraints.Add(ids[b]);
                        polygonArea += NavPoint.Orient(default, a, b);
                    }
                }
                report.Detail("vertices.txt", vertices.Select((p, i) => $"{i}: {p}"));
                report.Detail("constraints.txt", Pairs(constraints));
                indices = FPConstrainedDelaunay.Triangulate(vertices.Select(p => (long)p.X).ToArray(),
                    vertices.Select(p => (long)p.Y).ToArray(), constraints.ToArray());
                report.Detail("triangles.txt", Enumerable.Range(0, indices.Length / 3)
                    .Select(i => $"{i}: {indices[i * 3]} {indices[i * 3 + 1]} {indices[i * 3 + 2]}"));
                long area = 0;
                for (int i = 0; i < indices.Length; i += 3)
                    area += NavPoint.Orient(vertices[indices[i]], vertices[indices[i + 1]], vertices[indices[i + 2]]);
                if (area != polygonArea) throw new InvalidDataException($"Doubled area mismatch {area} vs {polygonArea}.");
            }, "walkable.txt");
            NavMeshData mesh = null;
            report.Run(8, () =>
            {
                mesh = NavMeshData.Build(LanePolygons.Radius, vertices, indices, constraints.ToArray());
                report.Detail("topology.txt", Enumerable.Range(0, mesh.TriangleCount).Select(i =>
                    $"{i}: region={mesh.Region(i)} oppositeEdges={mesh.Across(i * 3)},{mesh.Across(i * 3 + 1)},{mesh.Across(i * 3 + 2)}"));
                report.Detail("edges.txt", Enumerable.Range(0, mesh.BoundaryCount).Select(i => mesh.Boundary(i).ToString()));
                report.Detail("index.txt", mesh.DescribeIndex());
            }, "vertices.txt", "constraints.txt", "triangles.txt");
            return mesh;
        }

        private static IEnumerable<string> Pairs(List<int> edges)
        {
            for (int i = 0; i < edges.Count; i += 2) yield return $"{edges[i]} {edges[i + 1]}";
        }
    }
}
