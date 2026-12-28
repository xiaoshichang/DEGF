using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Moba.Battle;
using Moba.Client;

namespace Moba.Editor
{
    internal static class LaneSurfaceCheck
    {
        internal static BattleNavigationMap Create(LanePolygons polygons, List<NavMeshData> meshes, LaneBakeReport report)
        {
            var contours = new List<TerrainContour> { new(BattleTerrain.Ground, polygons.Boundary) };
            contours.AddRange(polygons.Walls.Select(w => new TerrainContour(BattleTerrain.Wall, w)));
            foreach (var region in polygons.Regions)
            {
                contours.Add(new TerrainContour(region.kind == LaneShape.Usage.Lane ? BattleTerrain.Lane : BattleTerrain.Base, region.points));
            }
            var map = new BattleNavigationMap(contours.ToArray(), meshes.ToArray());
            var mesh = meshes[meshes.Count - 1];
            report.Detail("clearance.txt", CheckEdges(mesh, map));
            report.Detail("spawn.txt", CheckSpawns(mesh));
            return map;
        }

        internal static IEnumerable<string> CheckSpawns(NavMeshData mesh)
        {
            int mid = mesh.FindTriangle(default);
            if (mid < 0)
            {
                throw new InvalidDataException("Center of Lane is blocked.");
            }
            var finder = new NavMeshPathfinder(mesh);
            string Route(NavPoint from, NavPoint to)
            {
                var path = finder.FindPath(from, to);
                if (path.Length == 0 || !new NavPoint(path[path.Length - 1]).Equals(to))
                {
                    throw new InvalidDataException($"Cannot reach {to} from {from}.");
                }
                return $"from={from} to={to} portals={finder.EntryEdges.Count} path={string.Join(" ", path.Select(p => new NavPoint(p)))}";
            }
            for (int seat = 1; seat <= BattleSeat.Capacity; ++seat)
            {
                var spawn = new NavPoint(HeroInitData.SpawnAt(seat));
                int triangle = mesh.FindTriangle(spawn);
                if (triangle < 0 || mesh.Region(mid) != mesh.Region(triangle))
                {
                    throw new InvalidDataException($"Spawn {seat} at {spawn} cannot reach center.");
                }
                yield return $"seat={seat} position={spawn} triangle={triangle} region={mesh.Region(triangle)} center={mid} {Route(spawn, default)}";
            }
            foreach (int side in new[] { -1, 1 })
            {
                var left = new NavPoint(-10 * NavPoint.Scale, side * 10 * NavPoint.Scale);
                var right = new NavPoint(-left.X, left.Y);
                yield return $"flank={side} {Route(left, right)}";
            }
        }

        private static IEnumerable<string> CheckEdges(NavMeshData mesh, BattleNavigationMap map)
        {
            decimal required = (decimal)mesh.RadiusTicks * mesh.RadiusTicks;
            for (int i = 0; i < mesh.BoundaryCount; ++i)
            {
                int edge = mesh.Boundary(i);
                var a = mesh.Vertex(edge);
                var b = mesh.Vertex(NavMeshData.Next(edge));
                if ((map.TerrainAt(a) & BattleTerrain.Wall) != 0)
                {
                    throw new InvalidDataException($"Nav vertex {a} inside terrain.");
                }
                decimal min = decimal.MaxValue;
                foreach (var ring in map.Contours)
                {
                    if (ring.Kind != BattleTerrain.Wall && ring.Kind != BattleTerrain.Ground)
                    {
                        continue;
                    }
                    var c = ring.Points[ring.Points.Count - 1];
                    foreach (var d in ring.Points)
                    {
                        if (NavPoint.SegmentsMeet(a, b, c, d))
                        {
                            throw new InvalidDataException($"Nav edge {edge} intersects {c}-{d}.");
                        }
                        min = Math.Min(min, Math.Min(Squared(a, c, d), Squared(b, c, d)));
                        min = Math.Min(min, Math.Min(Squared(c, a, b), Squared(d, a, b)));
                        if (min < required)
                        {
                            throw new InvalidDataException($"Insufficient clearance at nav edge {edge} {a}-{b} near {c}-{d}.");
                        }
                        c = d;
                    }
                }
                yield return FormattableString.Invariant($"edge={edge} minDistanceMeters={Math.Sqrt((double)min) / NavPoint.Scale:F8}");
            }
        }

        private static decimal Squared(NavPoint p, NavPoint a, NavPoint b)
        {
            if (NavPoint.Dot(a, p, b) <= 0)
            {
                return NavPoint.Dot(a, p, p);
            }
            if (NavPoint.Dot(b, p, a) <= 0)
            {
                return NavPoint.Dot(b, p, p);
            }
            decimal cross = NavPoint.Orient(a, b, p);
            return cross * cross / NavPoint.Dot(a, b, b);
        }
    }
}
