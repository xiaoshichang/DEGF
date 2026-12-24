using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>生成的同步成员保留在独立值快照中。外部只读取已完成联动的英雄状态。</summary>
    public partial struct BattleHeroState
    {
        public FixedVector2 Position => SyncTransform.Position;
        public FixedVector2 Direction => SyncTransform.Direction;
        public FixedPoint CollisionRadius => SyncAttributes.CollisionRadius;
        public BattleAttributeValues Attributes => SyncAttributes;
        public int Health => SyncAttributes.Health;
        public int MaxHealth => SyncAttributes.MaxHealth;
        public int Mana => SyncAttributes.Mana;
        public BattleActionState Action => new()
        {
            ActionSequence = SyncAction.Current_ActionSequence,
            Slot = SyncAction.Current_Slot,
            Phase = SyncAction.Current_Phase,
            PhaseStartTime = SyncAction.Current_PhaseStartTime,
            PhaseDuration = SyncAction.Current_PhaseDuration
        };
        public BattleMovementValues Movement => SyncMovement;
        public BattleMoveIntent MoveIntent => new(SyncIntent.DirectionX, SyncIntent.DirectionY);
        public bool IsMoving => Movement.Locomotion == BattleLocomotionState.Run;

        internal void CaptureState(BattleHero hero)
        {
            SyncAttributes = hero.Attributes.Basis;
            Capture(hero);
            SyncAttributes.MoveSpeed = Movement.Speed;
            SyncAttributes.AttackIntervalSeconds = hero.Attributes.AttackIntervalSeconds.CurrentValue;
        }

        internal bool Complete(in BattleAttributeValues basis)
        {
            SyncAttributes.MoveSpeed = Movement.Speed;
            return Action.IsValid && BattleMovementCodec.InMap(Position) && Direction != FixedVector2.Zero
                && BattleMovementCodec.IsValid(Movement, MoveIntent)
                && (SyncIntent.TargetId != 0 || (SyncIntent.SecondTargetId == 0 && SyncIntent.LockedSlot == default))
                && (SyncIntent.SecondTargetId == 0 || SyncIntent.SecondTargetId != SyncIntent.TargetId)
                && SyncAttributes.MaxHealth > 0 && Health >= 0 && Health <= SyncAttributes.MaxHealth && Mana >= 0 && Mana <= basis.MaxMana
                && SyncAttributes.AttackRange > 0 && SyncAttributes.AttackDamage >= 0 && SyncAttributes.Armor >= 0 && SyncAttributes.MagicResist >= 0
                && SyncAttributes.Tenacity >= 0 && SyncAttributes.Tenacity <= 1
                && SyncAttributes.HealingReceivedMultiplier >= 0 && SyncAttributes.HealingReceivedMultiplier <= 1
                && SyncAttributes.TryUpdateAttackInterval(basis);
        }
    }
}
