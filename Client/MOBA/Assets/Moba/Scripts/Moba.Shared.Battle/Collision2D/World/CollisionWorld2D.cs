using System;
using System.Collections.Generic;
using System.Threading;
using FixedNumerics;

namespace Collision2D
{
    public sealed class CollisionWorld2D : ICollisionWorld2D
    {
        private sealed class Collider
        {
            public ColliderShape2D LocalShape;
            public FixedVector2 Position;
            public ColliderShape2D Shape;
            public AABB2D Bounds;
            public UniformGrid.Range Cells;
            public uint Layer;
            public bool Enabled;
        }

        private readonly struct Hit : IComparable<Hit>
        {
            public readonly ColliderId Id;
            public readonly GeometryHit2D Geometry;
            private readonly Geometry2D.ContactTime _time;

            public Hit(ColliderId id, GeometryHit2D geometry, Geometry2D.ContactTime time)
            {
                Id = id;
                Geometry = geometry;
                _time = time;
            }

            public int CompareTime(in Hit other)
            {
                int order = Geometry.Fraction.CompareTo(other.Geometry.Fraction);
                return order != 0 ? order : _time.CompareTo(other._time);
            }

            public int CompareTo(Hit other)
            {
                // 保证单命中与全量查询在同一世界内一致。序号不参与跨端业务优先级。
                int order = CompareTime(other);
                return order != 0 ? order : Id.Serial.CompareTo(other.Id.Serial);
            }
        }

        private static long _nextWorld;
        private readonly long _world = Interlocked.Increment(ref _nextWorld);
        private readonly Dictionary<ColliderId, Collider> _colliders = new Dictionary<ColliderId, Collider>();
        private UniformGrid _grid;
        private readonly List<Hit> _hits = new List<Hit>();
        private int _serial;

        public CollisionWorld2D() : this(4)
        {
        }

        public CollisionWorld2D(FixedPoint cellSize)
        {
            _grid = new UniformGrid(cellSize);
        }

        public int Count => _colliders.Count;

        public ColliderId Add(in ColliderShape2D shape, FixedVector2 position, uint layer)
        {
            EnsureAlive();
            ValidateLayer(layer);
            var id = new ColliderId(_world, checked(++_serial));
            var collider = new Collider { Layer = layer };
            Place(id, collider, shape, position);
            _colliders.Add(id, collider);
            _grid.Add(id, collider.Cells);
            collider.Enabled = true;
            return id;
        }

        public bool Remove(ColliderId id)
        {
            EnsureAlive();
            if (!_colliders.TryGetValue(id, out var collider))
            {
                return false;
            }
            if (collider.Enabled)
            {
                _grid.Remove(id, collider.Cells);
            }
            return _colliders.Remove(id);
        }

        public void SetPosition(ColliderId id, FixedVector2 position)
        {
            var collider = Get(id);
            Place(id, collider, collider.LocalShape, position);
        }

        public void SetShape(ColliderId id, in ColliderShape2D shape)
        {
            var collider = Get(id);
            Place(id, collider, shape, collider.Position);
        }

        // 在改变旧索引前完成坐标和包围盒计算。定点溢出时原碰撞体保持不变。
        private void Place(ColliderId id, Collider collider, in ColliderShape2D local, FixedVector2 position)
        {
            var shape = local.At(position);
            var bounds = shape.Bounds;
            var cells = _grid.GetRange(bounds);
            if (collider.Enabled && !cells.SameCells(collider.Cells))
            {
                _grid.Remove(id, collider.Cells);
                _grid.Add(id, cells);
            }
            collider.LocalShape = local;
            collider.Position = position;
            collider.Shape = shape;
            collider.Bounds = bounds;
            collider.Cells = cells;
        }

        public void SetEnabled(ColliderId id, bool enabled)
        {
            var collider = Get(id);
            if (collider.Enabled == enabled)
            {
                return;
            }
            if (enabled)
            {
                _grid.Add(id, collider.Cells);
            }
            else
            {
                _grid.Remove(id, collider.Cells);
            }
            collider.Enabled = enabled;
        }

        public void SetLayer(ColliderId id, uint layer)
        {
            ValidateLayer(layer);
            Get(id).Layer = layer;
        }

        private static void ValidateLayer(uint layer)
        {
            if (layer == 0 || (layer & (layer - 1)) != 0)
            {
                throw new ArgumentOutOfRangeException(nameof(layer), "A collider must occupy exactly one layer.");
            }
        }

        private Collider Get(ColliderId id)
        {
            EnsureAlive();
            if (!_colliders.TryGetValue(id, out var collider))
            {
                throw new ArgumentException("The collider does not belong to this world or has been removed.", nameof(id));
            }
            return collider;
        }

        public QueryResult Overlap(in ColliderShape2D shape, FixedVector2 position, in CollisionFilter filter, Span<ColliderId> results)
        {
            EnsureAlive();
            var query = shape.At(position);
            var bounds = query.Bounds;
            int total = 0;
            foreach (var id in _grid.Query(bounds))
            {
                var collider = _colliders[id];
                if (Matches(id, collider, filter, bounds) && query.Intersects(collider.Shape))
                {
                    if (total < results.Length)
                    {
                        results[total] = id;
                    }
                    total++;
                }
            }
            return new QueryResult(total, results.Length);
        }

        private static bool Matches(ColliderId id, Collider collider, in CollisionFilter filter, in AABB2D bounds)
        {
            return id != filter.Exclude && (collider.Layer & filter.LayerMask) != 0 && Geometry2D.Intersects(bounds, collider.Bounds);
        }

        public bool Raycast(in Segment2D ray, in CollisionFilter filter, out CollisionHit2D hit)
        {
            Span<CollisionHit2D> first = stackalloc CollisionHit2D[1];
            bool found = RaycastAll(ray, filter, first).WrittenCount != 0;
            hit = found ? first[0] : default;
            return found;
        }

        public QueryResult RaycastAll(in Segment2D ray, in CollisionFilter filter, Span<CollisionHit2D> results)
        {
            EnsureAlive();
            return Cast(new Geometry2D.Sweep(ray), Geometry2D.Bounds(ray), filter, results);
        }

        public bool CircleCast(in Circle2D circle, FixedVector2 displacement, in CollisionFilter filter, out CollisionHit2D hit)
        {
            Span<CollisionHit2D> first = stackalloc CollisionHit2D[1];
            bool found = CircleCastAll(circle, displacement, filter, first).WrittenCount != 0;
            hit = found ? first[0] : default;
            return found;
        }

        public QueryResult CircleCastAll(in Circle2D circle, FixedVector2 displacement, in CollisionFilter filter, Span<CollisionHit2D> results)
        {
            EnsureAlive();
            var path = new Segment2D(circle.Center, circle.Center + displacement);
            ColliderShape2D swept = new Capsule2D(path, circle.Radius);
            return Cast(new Geometry2D.Sweep(circle, displacement), swept.Bounds, filter, results);
        }

        private QueryResult Cast(in Geometry2D.Sweep sweep, in AABB2D bounds, in CollisionFilter filter, Span<CollisionHit2D> results)
        {
            _hits.Clear();
            int total = 0;
            Hit first = default;
            foreach (var id in _grid.Query(bounds))
            {
                var collider = _colliders[id];
                if (!Matches(id, collider, filter, bounds) || !collider.Shape.Cast(sweep, out var geometry, out var time))
                {
                    continue;
                }
                var hit = new Hit(id, geometry, time);
                if (results.Length == 1)
                {
                    if (total == 0 || hit.CompareTo(first) < 0)
                    {
                        first = hit;
                    }
                }
                else if (results.Length > 1)
                {
                    _hits.Add(hit);
                }
                total++;
            }

            var result = new QueryResult(total, results.Length);
            if (result.WrittenCount == 0)
            {
                return result;
            }
            if (results.Length == 1)
            {
                results[0] = new CollisionHit2D(first.Id, first.Geometry, 0);
                return result;
            }

            // 先排序再截断，确保小缓冲区也能得到最早的接触。相同精确时刻属于同一组。
            _hits.Sort();
            int group = 0;
            for (int i = 0; i < result.WrittenCount; i++)
            {
                var hit = _hits[i];
                if (i > 0 && hit.CompareTime(_hits[i - 1]) != 0)
                {
                    group++;
                }
                results[i] = new CollisionHit2D(hit.Id, hit.Geometry, group);
            }
            return result;
        }

        private void EnsureAlive()
        {
            if (_grid == null)
            {
                throw new InvalidOperationException("The collision world is no longer active.");
            }
        }

        public void Clear()
        {
            EnsureAlive();
            _grid.Clear();
            _colliders.Clear();
            _hits.Clear();
        }

        /// <summary>仅由所属战斗在结束时调用。清空世界并阻止旧引用继续注册或查询。</summary>
        void ICollisionWorld2D.UnInit()
        {
            Clear();
            _grid = null;
        }
    }
}
