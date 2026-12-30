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
            AbilityId = SyncAction.Current_AbilityId,
            ActionSequence = SyncAction.Current_ActionSequence,
            Slot = SyncAction.Current_Slot,
            CommandSeq = SyncAction.Current_CommandSeq,
            TargetId = SyncAction.Current_TargetId,
            Phase = SyncAction.Current_Phase,
            PhaseStartTime = SyncAction.Current_PhaseStartTime,
            PhaseDuration = SyncAction.Current_PhaseDuration,
            Point = SyncAction.Current_Point
        };
        public uint AttackCommandSeq => SyncIntent.AttackCommandSeq;
        public bool ConsumeOnRelease => SyncIntent.ConsumeOnRelease;
        public uint LockedTargetId => SyncIntent.TargetId;
        public FixedPoint NextAttackTime => SyncAbilities.NextAttackTime;
        public FixedPoint CooldownEnd(AbilitySlot slot) => slot switch
        {
            AbilitySlot.Skill1 => SyncAbilities.Cooldown1,
            AbilitySlot.Skill2 => SyncAbilities.Cooldown2,
            AbilitySlot.Skill3 => SyncAbilities.Cooldown3,
            _ => throw new System.ArgumentOutOfRangeException(nameof(slot))
        };
        public uint LastBlink => SyncAbilities.LastBlink;
        public int OverrideCount => SyncAbilities.Overrides.Count;
        public BattleAbilityOverrideState Override(int index) => SyncAbilities.Overrides[index];
        public int AreaCount => SyncAbilities.Areas.Count;
        public BattleAreaState Area(int index) => SyncAbilities.Areas[index];
        public int BuffCount => SyncAbilities.Buffs.Count;
        public BattleBuffState Buff(int index) => SyncAbilities.Buffs[index];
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
                || current.ActionSequence != (Action.CommandSeq != 0 ? Action.ActionSequence : 0)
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
                return previous.Type == BattleAnimationType.Idle && current.Type is BattleAnimationType.Idle or BattleAnimationType.Death
                    && current.StartTime == 0;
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
                {
                    if (init.Heroes[i].EntityId.Value == id)
                    {
                        return init.Heroes[i].Seat.TeamId != source.Seat.TeamId;
                    }
                }
                return false;
            }

            bool ValidActionTarget(BattleActionState action, FixedVector2 position, bool blocked)
            {
                if (action.ActionSequence == 0)
                {
                    return action.AbilityId == 0 && action.Point == FixedVector2.Zero;
                }
                var ability = source.Definition.Resolve(action.Slot, action.AbilityId);
                if (ability == null)
                {
                    return false;
                }
                if (action.CommandSeq == 0)
                {
                    return action.TargetId == 0 && action.Point == FixedVector2.Zero;
                }
                if (ability.Graph == null)
                {
                    return false;
                }
                if (action.Phase == AbilityPhase.Holding && (ability.InputTrigger != AbilityInputTrigger.Hold ||
                    action.PhaseDuration != ability.Graph.HoldDuration))
                {
                    return false;
                }
                if (action.Phase == AbilityPhase.Channeling &&
                    (!ability.Graph.HasChannel || action.PhaseDuration != ability.Graph.Channel.Duration))
                {
                    return false;
                }
                if (action.Phase == AbilityPhase.Dashing)
                {
                    // 贴墙裁剪时，导航在接触点的相邻刻度内选取可达点。
                    if (!ability.Graph.HasDash || action.PhaseDuration <= 0 || !blocked ||
                        !BattleMovementCodec.InMap(action.Point) ||
                        !FixedVector2.WithinDistance(position, action.Point, ability.CastRange, FixedPoint.FromRaw(4)))
                    {
                        return false;
                    }
                }
                else if (ability.TargetType == AbilityTargetType.Point && (action.Phase is AbilityPhase.Windup or AbilityPhase.Channeling ||
                    action.Phase == AbilityPhase.Recovery && ability.Graph.HasCircle))
                {
                    if (!BattleMovementCodec.InMap(action.Point))
                    {
                        return false;
                    }
                }
                else if (action.Point != FixedVector2.Zero)
                {
                    return false;
                }
                switch (ability.TargetType)
                {
                    case AbilityTargetType.Enemy:
                    case AbilityTargetType.EnemyPair:
                        return Enemy(action.TargetId);
                    case AbilityTargetType.Self:
                        return action.TargetId == source.EntityId.Value;
                    case AbilityTargetType.Ally:
                        for (int i = 0; i < init.Heroes.Count; ++i)
                        {
                            if (init.Heroes[i].EntityId.Value == action.TargetId)
                            {
                                return init.Heroes[i].Seat.TeamId == source.Seat.TeamId;
                            }
                        }
                        return false;
                    default:
                        return action.TargetId == 0;
                }
            }

            bool locked = SyncIntent.LockedSlot == AbilitySlot.BasicAttack && LockedTargetId != 0;
            if (NextAttackTime < 0 || locked != (AttackCommandSeq != 0) || (!locked && ConsumeOnRelease) ||
                (locked && (SyncIntent.SecondTargetId != 0 || !Enemy(LockedTargetId))) ||
                !ValidActionTarget(Action, Position, Movement.IsBlocked))
            {
                return false;
            }
            var now = FixedPoint.FromRatio((long)frameID, BattleInstance.FrameRate);
            for (var ability = AbilitySlot.Skill1; ability <= AbilitySlot.Skill3; ++ability)
            {
                var end = CooldownEnd(ability);
                if (end < 0 || end > 0 && (source.Definition[ability].Graph == null ||
                    end > FixedPoint.FromRatio((long)frameID, BattleInstance.FrameRate) + source.Definition[ability].CooldownSeconds))
                {
                    return false;
                }
            }

            uint last = 0;
            for (int i = 0; i < AreaCount; ++i)
            {
                var area = Area(i);
                if (area.Id <= last || area.Slot is < AbilitySlot.Skill1 or > AbilitySlot.Skill3 ||
                    area.Start < 0 || area.Start > now || area.End <= now || !BattleMovementCodec.InMap(area.Center))
                {
                    return false;
                }
                var node = source.Definition.Resolve(area.Slot, area.AbilityId)?.Graph?.FindNode(area.NodeId, AbilityNodeKind.CreateArea);
                if (node == null || area.End != area.Start + node.Duration)
                {
                    return false;
                }
                last = area.Id;
            }
            last = 0;
            int grants = 0;
            for (int i = 0; i < BuffCount; ++i)
            {
                var buff = Buff(i);
                if (buff.Id <= last || buff.Stacks < 1 || buff.Start < 0 || buff.Start > now || buff.End <= now ||
                    LifeState != BattleLifeState.Alive || buff.Slot > AbilitySlot.Skill3)
                {
                    return false;
                }
                AbilityNodeDefinition node = null;
                foreach (var caster in init.Heroes)
                {
                    if (caster.EntityId.Value == buff.SourceId)
                    {
                        node = caster.Definition.Resolve(buff.Slot, buff.AbilityId)?.Graph?.FindBuff(buff.BuffId);
                    }
                }
                if (node == null || buff.End > now + node.Buff.Duration ||
                    node.Binding != BuffLifetimeBinding.Area && !node.Buff.ScalesWithTenacity && buff.End < buff.Start + node.Buff.Duration ||
                    node.Buff.MaxStacks > 1 && buff.Stacks > node.Buff.MaxStacks)
                {
                    return false;
                }
                if (node.Binding == BuffLifetimeBinding.Toggle)
                {
                    if (buff.SourceId != source.EntityId.Value)
                    {
                        return false;
                    }
                    for (int j = 0; j < i; ++j)
                    {
                        var other = Buff(j);
                        if (other.SourceId == buff.SourceId && other.BuffId == buff.BuffId && other.Slot == buff.Slot)
                        {
                            return false;
                        }
                    }
                }
                for (int j = 0; j < SyncAbilities.Overrides.Count; ++j)
                {
                    var grant = SyncAbilities.Overrides[j];
                    if (grant.BuffInstanceId != buff.Id)
                    {
                        continue;
                    }
                    if (grant.Slot < AbilitySlot.BasicAttack || grant.Slot > AbilitySlot.Skill3 ||
                        j > 0 && SyncAbilities.Overrides[j - 1].Slot >= grant.Slot ||
                        !node.Buff.Grants(grant.Slot, grant.AbilityId) ||
                        !source.Definition.OverrideAbilities.TryGetValue((grant.Slot, grant.AbilityId), out var skill) ||
                        grant.CooldownEnd < 0 || grant.CooldownEnd > now + skill.CooldownSeconds)
                    {
                        return false;
                    }
                    ++grants;
                }
                last = buff.Id;
            }
            if (grants != SyncAbilities.Overrides.Count)
            {
                return false;
            }
            last = 0;
            for (int i = 0; i < ProjectileCount; ++i)
            {
                var shot = Projectile(i);
                if (shot.Id <= last || shot.ActionSequence == 0 ||
                    shot.LaunchTime < 0 || shot.LaunchTime > FixedPoint.FromRatio((long)frameID, BattleInstance.FrameRate) ||
                    !BattleMovementCodec.InMap(shot.Position))
                {
                    return false;
                }
                var ability = source.Definition.Resolve(shot.Slot, shot.AbilityId);
                var node = ability?.Graph?.FindNode(shot.NodeId, AbilityNodeKind.CreateProjectile);
                if (node == null)
                {
                    return false;
                }
                if (node.ProjectileType == ProjectileType.Tracking)
                {
                    if (!Enemy(shot.TargetId) || shot.Step != FixedVector2.Zero ||
                        (shot.Slot == AbilitySlot.BasicAttack ? ability.AttackType != BasicAttackType.Ranged || shot.Damage <= 0 : shot.Damage != 0))
                    {
                        return false;
                    }
                }
                else
                {
                    if (shot.Slot == AbilitySlot.BasicAttack || shot.TargetId != 0 || shot.Damage != 0)
                    {
                        return false;
                    }
                    var bound = node.Speed / BattleInstance.FrameRate + FixedPoint.FromRaw(2);
                    if (FixedMath.Abs(shot.Step.X) > bound || FixedMath.Abs(shot.Step.Y) > bound)
                    {
                        return false;
                    }
                }
                last = shot.Id;
            }
            return true;
        }

        internal bool Complete(in BattleEntityAttributeValues basis, ulong frameID)
        {
            SyncAttributes.MoveSpeed = Movement.Speed;
            bool dead = LifeState == BattleLifeState.Dead;
            if (LifeState == BattleLifeState.PendingDeath || dead != (Health == 0) || dead != (CurrentAnimation.Type == BattleAnimationType.Death)
                || PhysicalShield < 0 || MagicalShield < 0 || UniversalShield < 0)
            {
                return false;
            }
            if (dead)
            {
                if (RespawnTime <= FixedPoint.FromRatio((long)frameID, BattleInstance.FrameRate) || TotalShield != 0 ||
                    Action.ActionSequence != 0 || !MoveIntent.IsZero || Movement.Control != BattleMovementControl.None ||
                    SyncIntent.TargetId != 0 || SyncIntent.HeldCommandSeq != 0)
                {
                    return false;
                }
            }
            else if (RespawnTime != 0)
            {
                return false;
            }
            return Action.IsValid && IsAnimationValid(frameID) && BattleMovementCodec.InMap(Position) && Direction != FixedVector2.Zero
                && BattleMovementCodec.IsValid(Movement, MoveIntent)
                && (SyncIntent.TargetId != 0 || (SyncIntent.SecondTargetId == 0 && SyncIntent.LockedSlot == default))
                && (SyncIntent.SecondTargetId == 0 || SyncIntent.SecondTargetId != SyncIntent.TargetId)
                && SyncAttributes.MaxHealth > 0 && Health >= 0 && Health <= SyncAttributes.MaxHealth && Mana >= 0 && Mana <= basis.MaxMana
                && CollisionRadius > 0 && SyncAttributes.AttackRange > 0 && SyncAttributes.AttackDamage >= 0
                && SyncAttributes.Armor >= 0 && SyncAttributes.MagicResist >= 0
                && SyncAttributes.Tenacity >= 0 && SyncAttributes.Tenacity <= 1
                && SyncAttributes.HealingReceivedMultiplier >= 0 && SyncAttributes.HealingReceivedMultiplier <= 1
                && SyncAttributes.TryUpdateAttackInterval(basis);
        }
    }
}
