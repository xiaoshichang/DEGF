using System;
using FixedNumerics;

namespace Collision2D
{
    /// <summary>单线程碰撞查询。形状按位置平移，修改立即生效，Count 包括已禁用的碰撞体。</summary>
    public interface ICollisionWorld2D
    {
        int Count { get; }
        ColliderId Add(in ColliderShape2D shape, FixedVector2 position, uint layer);
        bool Remove(ColliderId id);
        void SetPosition(ColliderId id, FixedVector2 position);
        void SetShape(ColliderId id, in ColliderShape2D shape);
        void SetEnabled(ColliderId id, bool enabled);
        void SetLayer(ColliderId id, uint layer);
        void Clear();
        void UnInit();

        /// <summary>重叠结果无顺序保证。缓冲区不足时仍返回命中总数。</summary>
        QueryResult Overlap(in ColliderShape2D shape, FixedVector2 position, in CollisionFilter filter, Span<ColliderId> results);

        bool Raycast(in Segment2D ray, in CollisionFilter filter, out CollisionHit2D hit);
        QueryResult RaycastAll(in Segment2D ray, in CollisionFilter filter, Span<CollisionHit2D> results);
        bool CircleCast(in Circle2D circle, FixedVector2 displacement, in CollisionFilter filter, out CollisionHit2D hit);
        QueryResult CircleCastAll(in Circle2D circle, FixedVector2 displacement, in CollisionFilter filter, Span<CollisionHit2D> results);
    }

    /// <summary>仅在创建它的世界内有效。序号在移除和 Clear 后均不复用。</summary>
    public readonly struct ColliderId : IEquatable<ColliderId>
    {
        private readonly long _world;
        internal int Serial { get; }

        internal ColliderId(long world, int serial)
        {
            _world = world;
            Serial = serial;
        }

        public bool Equals(ColliderId other) => Serial == other.Serial && _world == other._world;
        public override bool Equals(object obj) => obj is ColliderId other && Equals(other);
        public override int GetHashCode() => _world.GetHashCode() ^ Serial;
        public static bool operator ==(ColliderId left, ColliderId right) => left.Equals(right);
        public static bool operator !=(ColliderId left, ColliderId right) => !left.Equals(right);
    }

    public readonly struct CollisionFilter
    {
        public static CollisionFilter All => new CollisionFilter(uint.MaxValue);

        public CollisionFilter(uint layerMask, ColliderId exclude = default)
        {
            LayerMask = layerMask;
            Exclude = exclude;
        }

        public uint LayerMask { get; }
        public ColliderId Exclude { get; }
    }

    public readonly struct QueryResult
    {
        internal QueryResult(int total, int capacity)
        {
            TotalCount = total;
            WrittenCount = Math.Min(total, capacity);
        }

        public int WrittenCount { get; }
        public int TotalCount { get; }
        public bool IsTruncated => WrittenCount < TotalCount;
    }

    public readonly struct CollisionHit2D
    {
        internal CollisionHit2D(ColliderId collider, GeometryHit2D geometry, int contactGroup)
        {
            Collider = collider;
            Geometry = geometry;
            ContactGroup = contactGroup;
        }

        public ColliderId Collider { get; }
        public GeometryHit2D Geometry { get; }

        /// <summary>同一次查询内按精确接触时间从零分组。组内的业务优先级由调用方决定。</summary>
        public int ContactGroup { get; }
    }
}
