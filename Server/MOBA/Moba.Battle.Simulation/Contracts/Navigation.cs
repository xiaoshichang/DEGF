using System.Text.Json;

namespace Moba.Battle.Simulation;

internal sealed partial class ContractRun
{
    private NavMeshData? navigationMesh;

    private NavMeshData ReadMesh(JsonElement surface) => NavMeshData.Build(assets.Map.Surface(assets.Map.Radius).RadiusTicks,
        surface.GetProperty("vertices").EnumerateArray().Select(p => new NavPoint(BattleCaseRunner.Vector(p))).ToArray(),
        surface.GetProperty("triangles").Deserialize<int[]>()!, surface.GetProperty("boundary").Deserialize<int[]>()!);

    // 缺省使用正式地图，局部拓扑用例可在初态声明独立导航面。
    private object Navigation(JsonElement input)
    {
        static NavPoint Point(JsonElement p) => new(BattleCaseRunner.Vector(p));

        var map = assets.Map;
        if (input.TryGetProperty("action", out var action) && action.GetString() == "handshake")
        {
            var packet = BattleInitDataCodec.Encode(run.Init, map);
            // 去掉仅用于显示的区域，保留相同的导航面和全部出生位。
            var other = new BattleNavigationMap(map.Contours.Where(c => c.Kind != BattleTerrain.Base).ToArray(), map.Surfaces.ToArray());
            other.Write(Stream.Null);
            bool Accept(BattleNavigationMap m) =>
                BattleInitDataCodec.TryDecode(run.Init.BattleId, packet, assets.Heroes, m, out _);
            return new { original = Accept(map), changed = Accept(other) };
        }
        var finder = new NavMeshPathfinder(navigationMesh ?? map.Surface(map.Radius));
        var query = finder.Query;
        var end = Point(input.GetProperty("to"));
        bool? wall = navigationMesh != null ? null : (map.TerrainAt(end) & BattleTerrain.Wall) != 0;
        bool stand = query.CanStand(end);
        if (!input.TryGetProperty("from", out _))
        {
            return new { wall, stand };
        }

        var start = Point(input.GetProperty("from"));
        bool direct = query.TraceSegment(start, end, out var hit);
        var slide = query.MoveAndSlide(start, end);
        var path = finder.FindPath(start, end);
        var previous = start;
        foreach (var corner in path)
        {
            var p = new NavPoint(corner);
            if (!query.CanMove(previous, p))
            {
                throw new ScenarioFailure($"Blocked segment {previous} -> {p}.");
            }
            previous = p;
        }
        return new
        {
            wall, stand, direct,
            contact = direct ? null : Position(hit.Position.Position),
            slide = Position(slide.Position),
            reachable = query.CanMove(start, slide),
            searched = finder.EntryEdges.Count > 0,
            portals = finder.EntryEdges.Count,
            cornerCount = path.Length,
            corners = path.Select(Position).ToArray(),
            destination = Position(previous.Position),
            repeatable = path.SequenceEqual(finder.FindPath(start, end))
        };
    }
}
