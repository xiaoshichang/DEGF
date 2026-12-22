using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>服务器冻结身份和初始姿态，双端按英雄 ID 引用本地只读定义。</summary>
    public readonly struct HeroInitData
    {
        public BattleSeat Seat { get; }
        public BattleEntityId EntityId { get; }
        public FixedVector2 SpawnPosition { get; }
        public FixedVector2 SpawnDirection { get; }
        public HeroDefinition Definition { get; }
        public BattleAttributeValues Attributes => Definition.Attributes;
        public FixedPoint CollisionRadius => Attributes.CollisionRadius;

        public HeroInitData(BattleSeat seat, BattleEntityId entityId, FixedVector2 spawnPosition, FixedVector2 spawnDirection,
            HeroDefinition definition)
        {
            Seat = seat;
            EntityId = entityId;
            SpawnPosition = spawnPosition;
            SpawnDirection = spawnDirection;
            Definition = definition;
        }
    }
}
