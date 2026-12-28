using System;
using System.Collections.Generic;
using Collision2D;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>一局独占一个碰撞世界，统一维护碰撞体与逻辑实体的对应关系。</summary>
    public sealed class BattleCollisionSystem : BattleSystem
    {
        public const uint UnitLayer = 1u;
        public const uint TerrainLayer = 2u;
        private readonly Dictionary<ColliderId, BattleEntityId> _owners = new();
        private readonly Dictionary<ColliderId, int> _terrainEdges = new();
        private BattleNavigationMap _map;
        private ICollisionWorld2D _world;

        public int Count => _world.Count;

        protected override void OnInit()
        {
            _world = new CollisionWorld2D();
        }

        protected override void OnUnInit()
        {
            _owners.Clear();
            _terrainEdges.Clear();
            _map = null;
            _world?.UnInit();
            _world = null;
        }

        public ColliderId AddCollider(BattleEntityId entityId, in ColliderShape2D shape, FixedVector2 position, uint layer)
        {
            var id = _world.Add(shape, position, layer);
            _owners.Add(id, entityId);
            return id;
        }

        /// <summary>按地图轮廓顺序分配稳定边号。场地与墙体共用地形层，角色的净空轮廓不进碰撞世界。</summary>
        internal void RegisterTerrain(BattleNavigationMap map)
        {
            _map = map;
            foreach (var ring in map.Contours)
            {
                if (ring.Kind != BattleTerrain.Ground && ring.Kind != BattleTerrain.Wall)
                {
                    continue;
                }
                var points = ring.Points;
                for (int i = 0; i < points.Count; ++i)
                {
                    var edge = new Segment2D(points[i].Position, points[(i + 1) % points.Count].Position);
                    var id = _world.Add(edge, FixedVector2.Zero, TerrainLayer);
                    _terrainEdges.Add(id, _terrainEdges.Count);
                }
            }
        }

        public bool TryGetTerrainEdge(ColliderId id, out int edge) => _terrainEdges.TryGetValue(id, out edge);

        public bool IsTerrain(FixedVector2 position) => (_map.TerrainAt(new NavPoint(position)) & BattleTerrain.Wall) != 0;

        public bool RemoveCollider(ColliderId id)
        {
            if (!_world.Remove(id))
            {
                return false;
            }
            _owners.Remove(id);
            return true;
        }

        public bool TryGetEntityId(ColliderId id, out BattleEntityId entityId) => _owners.TryGetValue(id, out entityId);
        internal void SetShape(ColliderId id, in ColliderShape2D shape) => _world.SetShape(id, shape);
        public void SetPosition(ColliderId id, FixedVector2 position) => _world.SetPosition(id, position);
        public void SetEnabled(ColliderId id, bool enabled) => _world.SetEnabled(id, enabled);

        public QueryResult Overlap(in ColliderShape2D shape, FixedVector2 position, in CollisionFilter filter, Span<ColliderId> results)
            => _world.Overlap(shape, position, filter, results);

        public bool Raycast(in Segment2D ray, in CollisionFilter filter, out CollisionHit2D hit)
            => _world.Raycast(ray, filter, out hit);

        public QueryResult RaycastAll(in Segment2D ray, in CollisionFilter filter, Span<CollisionHit2D> results)
            => _world.RaycastAll(ray, filter, results);

        public bool CircleCast(in Circle2D circle, FixedVector2 displacement, in CollisionFilter filter, out CollisionHit2D hit)
            => _world.CircleCast(circle, displacement, filter, out hit);

        public QueryResult CircleCastAll(in Circle2D circle, FixedVector2 displacement, in CollisionFilter filter, Span<CollisionHit2D> results)
            => _world.CircleCastAll(circle, displacement, filter, results);
    }
}
