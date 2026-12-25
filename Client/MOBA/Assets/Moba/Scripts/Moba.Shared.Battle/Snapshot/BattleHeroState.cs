using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>生成的同步成员保留在独立值快照中。外部只读取已完成联动的英雄状态。</summary>
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Auto)]
    public partial struct BattleHeroState
    {
        public FixedVector2 Position => SyncTransform.Position;
        public FixedVector2 Direction => SyncTransform.Direction;
        // 由本地英雄定义补齐，不写入网络快照。
        public FixedPoint PathingRadius { get; internal set; }
        public FixedPoint CollisionRadius => SyncAttributes.CollisionRadius;
        public BattleEntityAttributeValues Attributes => SyncAttributes;
        public int Health => SyncAttributes.Health;
        public int MaxHealth => SyncAttributes.MaxHealth;
        public BattleLifeState LifeState => SyncLife.State;
        public FixedPoint RespawnTime => SyncLife.RespawnTime;
        public int PhysicalShield => SyncShield.Physical;
        public int MagicalShield => SyncShield.Magical;
        public int UniversalShield => SyncShield.Universal;
        public long TotalShield => (long)PhysicalShield + MagicalShield + UniversalShield;
        public int Mana => SyncAttributes.Mana;
        public BattleAnimationState CurrentAnimation => new()
        {
            Type = SyncAnimation.Current_Type,
            Sequence = SyncAnimation.Current_Sequence,
            ActionSequence = SyncAnimation.Current_ActionSequence,
            StartTime = SyncAnimation.Current_StartTime
        };
        public BattleAnimationState PreviousAnimation => new()
        {
            Type = SyncAnimation.Previous_Type,
            Sequence = SyncAnimation.Previous_Sequence,
            ActionSequence = SyncAnimation.Previous_ActionSequence,
            StartTime = SyncAnimation.Previous_StartTime
        };
        public BattleActionState Action => new()
        {
            ActionSequence = SyncAction.Current_ActionSequence,
            Slot = SyncAction.Current_Slot,
            CommandSeq = SyncAction.Current_CommandSeq,
            TargetId = SyncAction.Current_TargetId,
            Phase = SyncAction.Current_Phase,
            PhaseStartTime = SyncAction.Current_PhaseStartTime,
            PhaseDuration = SyncAction.Current_PhaseDuration
        };
        public uint AttackCommandSeq => SyncIntent.AttackCommandSeq;
        public bool ConsumeOnRelease => SyncIntent.ConsumeOnRelease;
        public uint LockedTargetId => SyncIntent.TargetId;
        public FixedPoint NextAttackTime => SyncAbilities.NextAttackTime;
        public int ProjectileCount => SyncAbilities.Projectiles.Count;
        public BattleProjectileState Projectile(int index) => SyncAbilities.Projectiles[index];
        public BattleEntityMovementValues Movement => SyncMovement;
        public BattleMoveIntent MoveIntent => new(SyncIntent.DirectionX, SyncIntent.DirectionY);

        internal void CaptureState(BattleHero hero)
        {
            PathingRadius = hero.Definition.PathingRadius;
            SyncAttributes = hero.Attributes.Basis;
            Capture(hero);
            SyncAttributes.MoveSpeed = Movement.Speed;
            SyncAttributes.AttackIntervalSeconds = hero.Attributes.AttackIntervalSeconds.CurrentValue;
        }

        private bool IsAnimationValid(ulong frameID)
        {
            var current = CurrentAnimation;
            var previous = PreviousAnimation;
            if ((current.Type == BattleAnimationType.Attack) != (current.ActionSequence != 0)
                || (previous.Type == BattleAnimationType.Attack) != (previous.ActionSequence != 0)
                || current.ActionSequence != (Action.Slot == AbilitySlot.BasicAttack ? Action.ActionSequence : 0)
                || current.Sequence == 0 || previous.Sequence != current.Sequence - 1 || previous.Sequence > frameID
                || previous.StartTime < 0 || previous.StartTime > current.StartTime
                || current.StartTime > FixedPoint.FromRatio((long)frameID, BattleInstance.FrameRate)
                || (current.Type <= BattleAnimationType.Run && previous.Type <= BattleAnimationType.Run &&
                    (ulong)(current.StartTime * BattleInstance.FrameRate).ToLong() >= frameID))
            {
                return false;
            }
            if (previous.Sequence == 0)
            {
                return previous.Type == BattleAnimationType.Idle && (current.Type == BattleAnimationType.Idle || current.Type == BattleAnimationType.Death) && current.StartTime == 0;
            }
            return previous.Type != current.Type || (previous.StartTime < current.StartTime &&
                (current.Type == BattleAnimationType.Death || current.Type == BattleAnimationType.Attack &&
                    previous.ActionSequence != current.ActionSequence));
        }

        internal bool ValidateAttack(BattleInitData init, int slot, ulong frameID)
        {
            var source = init.Heroes[slot];
            bool Enemy(uint id)
            {
                for (int i = 0; i < init.Heroes.Count; ++i)
                    if (init.Heroes[i].EntityId.Value == id)
                        return init.Heroes[i].Seat.TeamId != source.Seat.TeamId;
                return false;
            }

            bool locked = SyncIntent.LockedSlot == AbilitySlot.BasicAttack && LockedTargetId != 0;
            if (NextAttackTime < 0 || locked != (AttackCommandSeq != 0) || (!locked && ConsumeOnRelease) ||
                (locked && (SyncIntent.SecondTargetId != 0 || !Enemy(LockedTargetId))) ||
                (Action.TargetId != 0 && !Enemy(Action.TargetId)) ||
                (ProjectileCount != 0 && source.Definition.BasicAttack.AttackType != BasicAttackType.Ranged)) return false;

            uint last = 0;
            for (int i = 0; i < ProjectileCount; ++i)
            {
                var shot = Projectile(i);
                if (shot.Id <= last || shot.ActionSequence == 0 || shot.Damage <= 0 ||
                    shot.LaunchTime < 0 || shot.LaunchTime > FixedPoint.FromRatio((long)frameID, BattleInstance.FrameRate) ||
                    !BattleMovementCodec.InMap(shot.Position) || !Enemy(shot.TargetId)) return false;
                last = shot.Id;
            }
            return true;
        }

        internal bool Complete(in BattleEntityAttributeValues basis, ulong frameID)
        {
            SyncAttributes.MoveSpeed = Movement.Speed;
            bool dead = LifeState == BattleLifeState.Dead;
            if (LifeState == BattleLifeState.PendingDeath || dead != (Health == 0) || dead != (CurrentAnimation.Type == BattleAnimationType.Death)
                || PhysicalShield < 0 || MagicalShield < 0 || UniversalShield < 0) return false;
            if (dead)
            {
                if (RespawnTime <= FixedPoint.FromRatio((long)frameID, BattleInstance.FrameRate) || TotalShield != 0 ||
                    Action.ActionSequence != 0 || !MoveIntent.IsZero || Movement.Control != BattleMovementControl.None ||
                    SyncIntent.TargetId != 0 || SyncIntent.HeldCommandSeq != 0) return false;
            }
            else if (RespawnTime != 0) return false;
            return Action.IsValid && IsAnimationValid(frameID) && BattleMovementCodec.InMap(Position) && Direction != FixedVector2.Zero
                && BattleMovementCodec.IsValid(Movement, MoveIntent)
                && (SyncIntent.TargetId != 0 || (SyncIntent.SecondTargetId == 0 && SyncIntent.LockedSlot == default))
                && (SyncIntent.SecondTargetId == 0 || SyncIntent.SecondTargetId != SyncIntent.TargetId)
                && SyncAttributes.MaxHealth > 0 && Health >= 0 && Health <= SyncAttributes.MaxHealth && Mana >= 0 && Mana <= basis.MaxMana
                && CollisionRadius > 0 && SyncAttributes.AttackRange > 0 && SyncAttributes.AttackDamage >= 0 && SyncAttributes.Armor >= 0 && SyncAttributes.MagicResist >= 0
                && SyncAttributes.Tenacity >= 0 && SyncAttributes.Tenacity <= 1
                && SyncAttributes.HealingReceivedMultiplier >= 0 && SyncAttributes.HealingReceivedMultiplier <= 1
                && SyncAttributes.TryUpdateAttackInterval(basis);
        }
    }
}
