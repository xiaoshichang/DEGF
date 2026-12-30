using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>召唤物有自己的身份、攻击和控制状态。主人只决定阵营和归属。</summary>
    public sealed class BattleSummon : BattleUnit
    {
        public override BattleEntityType EntityType => BattleEntityType.Summon;
        public BattleEntityId OwnerId { get; }
        public FixedPoint SpawnTime { get; }
        public FixedPoint ExpireTime { get; }
        public bool RemoveOnOwnerDeath { get; }
        internal uint ProxyFlags { get; private set; }

        internal BattleSummon(BattleEntityId id, BattleHero owner, SummonDefinition definition, BattleEntityAttributeValues initial,
            FixedVector2 position, FixedVector2 direction, FixedPoint start, FixedPoint end, bool removeOnOwnerDeath)
            : base(id, owner.TeamId, definition, position, direction, initial)
        {
            OwnerId = owner.Id;
            SpawnTime = start;
            ExpireTime = end;
            RemoveOnOwnerDeath = removeOnOwnerDeath;
        }

        internal override void RestoreState(BattleFrameState frame)
        {
            var state = frame.World.Summon(Id.Value);
            Transform.SetPosition(state.Position);
            Transform.Direction = state.Direction;
            Attributes.Health.SetResourceValue(state.Health);
            Attributes.MaxHealth.SetCurrentValue(state.MaxHealth);
            Attributes.CollisionRadius.SetCurrentValue(state.CollisionRadius);
            Collision.SetRadius(state.CollisionRadius);
            Shield.RestoreSummon(state.Physical, state.Magical, state.Universal);
            Action.RestoreSummon(state.Action);
            Animation.RestoreSummon(state.Animation);
            ProxyFlags = state.Flags;
        }
    }
}
