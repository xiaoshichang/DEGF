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
        public BattleEntityAttributeValues Attributes => Definition.Attributes;
        public FixedPoint CollisionRadius => Attributes.CollisionRadius;

        public static HeroInitData AtSpawn(BattleSeat seat, BattleEntityId id, HeroDefinition definition)
        {
            int facing = seat.TeamId == 1 ? 1 : -1;
            return new HeroInitData(seat, id, SpawnAt(seat.SeatId), new FixedVector2(facing, 0), definition);
        }

        public static FixedVector2 SpawnAt(int seatId)
        {
            int offset = ((seatId - 1) % BattleSeat.TeamSize - BattleSeat.TeamSize / 2) * 2;
            return new FixedVector2(seatId <= BattleSeat.TeamSize ? -65 : 65, offset);
        }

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
