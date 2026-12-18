using System;
using System.Collections.Generic;
using Collision2D;
using FixedNumerics;
using Moba.Battle.Serialization;
using static Moba.Battle.BattleNavigationMap;

namespace Moba.Battle
{
    /// <summary>单局静态地形导航。方向移动、寻路和表现插值共用按半径烘焙的净空网格。</summary>
    public sealed class BattleNavigationSystem : BattleSystem
    {
        private readonly Dictionary<FixedPoint, BattleNavigationMap> _grids = new();
        private readonly List<ColliderId> _walls = new();
        private readonly Dictionary<int, (int Cost, int Parent)> _visited = new();
        private readonly List<(int Total, int Estimate, int Cell)> _open = new();
        private readonly List<FixedVector2> _reverse = new();
        private BattleCollisionSystem _collision;

        public BattleNavigationMap Map { get; private set; }

        internal BattleNavigationSystem(BattleNavigationMap map)
        {
            Map = map;
        }

        /// <summary>碰撞层使用原始墙体，寻路层按半径共享净空网格。出生点必须位于可达区域。</summary>
        protected override void OnInit()
        {
            _collision = Battle.GetSystem<BattleCollisionSystem>();
            _grids.Add(Map.Radius, Map);
            foreach (var rect in Map.Regions)
            {
                if (rect.Terrain == BattleTerrain.Wall)
                {
                    var min = new FixedVector2(Edge(rect.Left), Edge(rect.Bottom));
                    var max = new FixedVector2(Edge(rect.Right), Edge(rect.Top));
                    _walls.Add(_collision.AddTerrain(new AABB2D(min, max)));
                }
            }
            foreach (var hero in Battle.GetSystem<BattleInitDataSystem>().Heroes)
            {
                if (!_grids.TryGetValue(hero.CollisionRadius, out var grid))
                {
                    grid = Bake(Map.Regions, hero.CollisionRadius);
                    _grids.Add(hero.CollisionRadius, grid);
                }
                if (!grid.CanStand(Cell(hero.SpawnPosition.X), Cell(hero.SpawnPosition.Y)))
                {
                    throw new InvalidOperationException($"Blocked spawn at seat {hero.Seat.SeatId}.");
                }
            }
        }

        protected override void OnUnInit()
        {
            foreach (var id in _walls)
            {
                _collision.RemoveCollider(id);
            }
            _walls.Clear();
            _grids.Clear();
            _collision = null;
            Map = null;
        }

        public bool CanMove(FixedVector2 start, FixedVector2 end, FixedPoint radius) => ClearLine(_grids[radius], start, end);

        /// <summary>先走到墙边，再将剩余位移投影到墙面。滑动遇到第二面墙时收住另一轴。</summary>
        internal FixedVector2 MoveAndSlide(FixedVector2 start, FixedVector2 step, FixedPoint radius)
        {
            var grid = _grids[radius];
            var end = start + step;
            if (Trace(grid, start, end, out var slide))
            {
                return end;
            }
            if (slide == start || Trace(grid, start, slide, out var corner))
            {
                return slide;
            }
            // 帧间按直线插值，最终线段也必须满足禁止切角的规则。
            return ClearLine(grid, start, corner) ? corner : start;
        }

        private static bool ClearLine(BattleNavigationMap grid, FixedVector2 start, FixedVector2 end) =>
            grid.CanStand(Cell(end.X), Cell(end.Y)) && Trace(grid, start, end, out _);

        // 网格左闭右开。正向撞到上界时退一个定点刻度，负向撞到下界时可直接停在边界上。
        private static FixedPoint WallLimit(int cell, int sign) =>
            sign > 0 ? Edge(cell + 1) - FixedPoint.FromRatio(1, Precision) : Edge(cell);

        /// <summary>按穿过格线的时刻遍历。首次碰撞只裁掉越过墙面的法向分量，保留切向终点。</summary>
        private static bool Trace(BattleNavigationMap grid, FixedVector2 start, FixedVector2 end, out FixedVector2 slide)
        {
            slide = start;
            int x = Cell(start.X), y = Cell(start.Y), tx = Cell(end.X), ty = Cell(end.Y);
            if (!grid.CanStand(x, y))
            {
                return false;
            }
            int sx = Math.Sign(tx - x), sy = Math.Sign(ty - y);
            long dx = BattleQuantization.Quantize(FixedMath.Abs(end.X - start.X), Precision);
            long dy = BattleQuantization.Quantize(FixedMath.Abs(end.Y - start.Y), Precision);
            long nx = BattleQuantization.Quantize(FixedMath.Abs(Edge(x + (sx > 0 ? 1 : 0)) - start.X), Precision);
            long ny = BattleQuantization.Quantize(FixedMath.Abs(Edge(y + (sy > 0 ? 1 : 0)) - start.Y), Precision);
            while (x != tx || y != ty)
            {
                long crossX = x == tx ? long.MaxValue : nx * dy;
                long crossY = y == ty ? long.MaxValue : ny * dx;
                bool enterX = crossX <= crossY, enterY = crossY <= crossX;
                int nextX = enterX ? x + sx : x, nextY = enterY ? y + sy : y;

                // 同时穿越两条格线时先判断两个侧格。单侧受阻沿该面滑动，正撞角点不任选一侧。
                bool hitX = crossX == crossY && !grid.CanStand(nextX, y);
                bool hitY = crossX == crossY && !grid.CanStand(x, nextY);
                if (!hitX && !hitY && !grid.CanStand(nextX, nextY))
                {
                    hitX = enterX;
                    hitY = enterY;
                }
                if (hitX || hitY)
                {
                    slide = new FixedVector2(hitX ? WallLimit(x, sx) : end.X, hitY ? WallLimit(y, sy) : end.Y);
                    return false;
                }
                x = nextX;
                y = nextY;
                nx += enterX ? Step : 0;
                ny += enterY ? Step : 0;
            }
            return true;
        }

        /// <summary>目标不可达时按同心方环就近投影到可达格中心，同距离按行优先选择。</summary>
        private static FixedVector2 ResolveTarget(BattleNavigationMap grid, FixedVector2 target)
        {
            int x = Math.Clamp(Cell(target.X), 0, Size - 1);
            int y = Math.Clamp(Cell(target.Y), 0, Size - 1);
            if (grid.CanStand(x, y))
            {
                return target;
            }

            int best = -1;
            long distance = long.MaxValue;
            int px = BattleQuantization.Quantize(target.X + HalfExtent, Precision);
            int py = BattleQuantization.Quantize(target.Y + HalfExtent, Precision);
            void Consider(int cx, int cy)
            {
                if (!grid.CanStand(cx, cy))
                {
                    return;
                }
                long dx = cx * Step + Step / 2 - px;
                long dy = cy * Step + Step / 2 - py;
                long square = dx * dx + dy * dy;
                int index = cy * Size + cx;
                if (square < distance || (square == distance && index < best))
                {
                    best = index;
                    distance = square;
                }
            }

            for (int ring = 1; ring < Size && (long)(ring - 1) * (ring - 1) * Step * Step <= distance; ++ring)
            {
                for (int i = -ring; i <= ring; ++i)
                {
                    Consider(x + i, y - ring);
                    Consider(x + i, y + ring);
                    if (i > -ring && i < ring)
                    {
                        Consider(x - ring, y + i);
                        Consider(x + ring, y + i);
                    }
                }
            }
            return Center(best % Size, best / Size);
        }

        /// <summary>输出不含起点，按移动顺序排列。直达时不建立 A* 搜索状态。</summary>
        public FixedVector2[] FindPath(FixedVector2 start, FixedVector2 target, FixedPoint radius)
        {
            var grid = _grids[radius];
            int x = Cell(start.X), y = Cell(start.Y);
            if (!grid.CanStand(x, y))
            {
                return Array.Empty<FixedVector2>();
            }
            target = ResolveTarget(grid, new FixedVector2(FixedMath.Clamp(target.X, -HalfExtent, HalfExtent),
                FixedMath.Clamp(target.Y, -HalfExtent, HalfExtent)));
            if (start == target)
            {
                return Array.Empty<FixedVector2>();
            }
            if (ClearLine(grid, start, target))
            {
                return new[] { target };
            }

            int tx = Cell(target.X), ty = Cell(target.Y);
            int goal = ty * Size + tx;
            _visited.Clear();
            _open.Clear();
            Push(x, y, 0, -1, tx, ty);
            while (_open.Count > 0)
            {
                var node = Pop();
                int cost = node.Total - node.Estimate;
                if (cost != _visited[node.Cell].Cost)
                {
                    continue;
                }
                if (node.Cell == goal)
                {
                    return Smooth(grid, start, target, goal);
                }
                x = node.Cell % Size;
                y = node.Cell / Size;
                for (int dy = -1; dy <= 1; ++dy)
                {
                    for (int dx = -1; dx <= 1; ++dx)
                    {
                        if ((dx == 0 && dy == 0) || !grid.CanStand(x + dx, y + dy))
                        {
                            continue;
                        }
                        bool diagonal = dx != 0 && dy != 0;
                        if (diagonal && (!grid.CanStand(x + dx, y) || !grid.CanStand(x, y + dy)))
                        {
                            continue;
                        }
                        Push(x + dx, y + dy, cost + (diagonal ? 14 : 10), node.Cell, tx, ty);
                    }
                }
            }
            return Array.Empty<FixedVector2>();
        }

        private FixedVector2[] Smooth(BattleNavigationMap grid, FixedVector2 start, FixedVector2 target, int goal)
        {
            _reverse.Clear();
            _reverse.Add(target);
            // A* 已检查每条相邻边，直线上只保留首尾，避免对长直路的每个格子重复做穿行检测。
            int previousStep = 0;
            for (int cell = goal; cell >= 0; cell = _visited[cell].Parent)
            {
                int parent = _visited[cell].Parent;
                int step = cell - parent;
                if (parent < 0 || step != previousStep)
                {
                    _reverse.Add(Center(cell % Size, cell / Size));
                }
                previousStep = step;
            }

            var path = new List<FixedVector2>();
            int next = _reverse.Count - 1;
            while (next >= 0)
            {
                while (next > 0 && ClearLine(grid, start, _reverse[next - 1]))
                {
                    --next;
                }
                var corner = _reverse[next--];
                if (corner != start)
                {
                    path.Add(corner);
                    start = corner;
                }
            }
            return path.ToArray();
        }

        // 八方向距离。小根堆按总成本、剩余成本、行优先格号打破平局，旧条目出堆时丢弃。
        private void Push(int x, int y, int cost, int parent, int tx, int ty)
        {
            int index = y * Size + x;
            if (_visited.TryGetValue(index, out var previous) && previous.Cost <= cost)
            {
                return;
            }
            _visited[index] = (cost, parent);
            int dx = Math.Abs(x - tx), dy = Math.Abs(y - ty);
            int h = 10 * Math.Max(dx, dy) + 4 * Math.Min(dx, dy);
            var item = (cost + h, h, index);
            int i = _open.Count;
            _open.Add(item);
            while (i > 0 && item.CompareTo(_open[(i - 1) / 2]) < 0)
            {
                _open[i] = _open[(i - 1) / 2];
                i = (i - 1) / 2;
            }
            _open[i] = item;
        }

        private (int Total, int Estimate, int Cell) Pop()
        {
            var result = _open[0];
            int last = _open.Count - 1;
            var item = _open[last];
            _open.RemoveAt(last);
            int i = 0;
            while (i * 2 + 1 < last)
            {
                int child = i * 2 + 1;
                if (child + 1 < last && _open[child + 1].CompareTo(_open[child]) < 0)
                {
                    ++child;
                }
                if (item.CompareTo(_open[child]) <= 0)
                {
                    break;
                }
                _open[i] = _open[child];
                i = child;
            }
            if (last > 0)
            {
                _open[i] = item;
            }
            return result;
        }
    }
}
