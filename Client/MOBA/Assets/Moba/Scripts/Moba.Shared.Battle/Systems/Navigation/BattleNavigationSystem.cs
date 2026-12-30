using System;
using System.Collections.Generic;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>每局按半径复用寻路工作区，实体移动和客户端表现只读查询同一个导航面。</summary>
    public sealed class BattleNavigationSystem : BattleSystem
    {
        private readonly Dictionary<FixedPoint, NavMeshPathfinder> _paths = new();
        public BattleNavigationMap Map { get; private set; }

        internal BattleNavigationSystem(BattleNavigationMap map)
        {
            Map = map;
        }

        /// <summary>注册原始地形，按每个角色的寻路半径检查出生点。</summary>
        protected override void OnInit()
        {
            Battle.GetSystem<BattleCollisionSystem>().RegisterTerrain(Map);
            foreach (var mesh in Map.Surfaces)
            {
                _paths.Add(FixedPoint.FromRaw(mesh.RadiusTicks), new NavMeshPathfinder(mesh));
            }
            var heroes = Battle.GetSystem<BattleInitDataSystem>().Heroes;
            if (heroes.Count == 0) return;
            foreach (var summon in heroes[0].Definition.Summons.Values)
            {
                Map.Surface(summon.PathingRadius);
            }
            foreach (var hero in heroes)
            {
                var mesh = Map.Surface(hero.PathingRadius);
                if (mesh.FindTriangle(new NavPoint(hero.SpawnPosition)) < 0)
                {
                    throw new InvalidOperationException($"Blocked spawn at seat {hero.Seat.SeatId}: {hero.SpawnPosition}.");
                }
            }
        }

        /// <summary>释放查询工作区。地形碰撞体随本局碰撞世界一同销毁。</summary>
        protected override void OnUnInit()
        {
            _paths.Clear();
            Map = null;
        }

        public NavMeshQuery Query(FixedPoint radius) => _paths[radius].Query;

        public bool CanStand(FixedVector2 point, FixedPoint radius) => Query(radius).CanStand(new NavPoint(point));

        public bool CanMove(FixedVector2 start, FixedVector2 end, FixedPoint radius) =>
            Query(radius).CanMove(new NavPoint(start), new NavPoint(end));

        public FixedVector2 MoveAndSlide(FixedVector2 start, FixedVector2 step, FixedPoint radius) =>
            Query(radius).MoveAndSlide(new NavPoint(start), new NavPoint(start + step)).Position;

        public FixedVector2[] FindPath(FixedVector2 start, FixedVector2 target, FixedPoint radius) =>
            _paths[radius].FindPath(new NavPoint(start), new NavPoint(target));
    }
}
