using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>服务器给单个席位分配的英雄身份、初始姿态及碰撞尺寸。</summary>
    public readonly struct HeroInitData
    {
        public BattleSeat Seat { get; }
        public BattleEntityId EntityId { get; }
        public FixedVector2 SpawnPosition { get; }
        public FixedVector2 SpawnDirection { get; }
        public FixedPoint CollisionRadius { get; }

        public HeroInitData(BattleSeat seat, BattleEntityId entityId, FixedVector2 spawnPosition, FixedVector2 spawnDirection, FixedPoint collisionRadius)
        {
            Seat = seat;
            EntityId = entityId;
            SpawnPosition = spawnPosition;
            SpawnDirection = spawnDirection;
            CollisionRadius = collisionRadius;
        }
    }
}
