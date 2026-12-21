using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>服务器冻结的英雄身份、初始姿态和基础属性。</summary>
    public readonly struct HeroInitData
    {
        public BattleSeat Seat { get; }
        public BattleEntityId EntityId { get; }
        public FixedVector2 SpawnPosition { get; }
        public FixedVector2 SpawnDirection { get; }
        public BattleAttributeValues Attributes { get; }
        public FixedPoint CollisionRadius => Attributes.CollisionRadius;

        public HeroInitData(BattleSeat seat, BattleEntityId entityId, FixedVector2 spawnPosition, FixedVector2 spawnDirection,
            in BattleAttributeValues attributes)
        {
            Seat = seat;
            EntityId = entityId;
            SpawnPosition = spawnPosition;
            SpawnDirection = spawnDirection;
            Attributes = attributes;
        }
    }
}
