using System;
using System.Collections.Generic;
using FixedNumerics;

namespace Moba.Battle
{
    public enum BattleDamageType : byte { Physical, Magical, True }
    public enum BattleShieldType : byte { Physical, Magical, Universal }
    public enum BattleDamageOutcome : byte { Applied, Immune, Blocked, InvalidTarget }

    /// <summary>出手时锁定归属。直接载体可消失，结算不要求施加者仍然存活。</summary>
    public readonly struct BattleEffectContext
    {
        public readonly BattleEntityId Instigator, Causer, OwnerId;
        public readonly int AbilityId;
        public readonly uint ActionSequence;
        public readonly FixedPoint CommitTime;

        public BattleEffectContext(BattleEntityId instigator, FixedPoint commitTime, BattleEntityId causer = default,
            int abilityId = 0, uint actionSequence = 0, BattleEntityId ownerId = default)
        {
            Instigator = instigator;
            OwnerId = ownerId.IsValid ? ownerId : instigator;
            Causer = causer.IsValid ? causer : instigator;
            AbilityId = abilityId;
            ActionSequence = actionSequence;
            CommitTime = commitTime;
        }
    }

    public readonly struct BattleDamageRequest
    {
        public readonly BattleEffectContext Context;
        public readonly BattleEntityId Target;
        public readonly BattleDamageType Type;
        public readonly FixedPoint Amount, BaseDamage, BaseDamageMultiplier, BonusDamage;
        public readonly int Penetration;
        public readonly BattleTagContainer Tags;
        public readonly FixedVector2 IncomingDirection;
        public bool IsDerived => Tags.HasTag(BattleTags.Damage_Derived);

        public BattleDamageRequest(BattleEffectContext context, BattleEntityId target, BattleDamageType type,
            FixedPoint amount, int penetration = 0, BattleTagContainer tags = default, FixedVector2 incomingDirection = default,
            FixedPoint bonusDamage = default, FixedPoint? baseDamageMultiplier = null)
        {
            Context = context;
            Target = target;
            Type = type;
            BaseDamage = amount;
            BaseDamageMultiplier = baseDamageMultiplier ?? 1;
            BonusDamage = bonusDamage;
            Amount = baseDamageMultiplier.HasValue ? amount * BaseDamageMultiplier + bonusDamage : amount + bonusDamage;
            Penetration = penetration;
            Tags = tags;
            IncomingDirection = incomingDirection;
        }
    }

    public readonly struct BattleHealRequest
    {
        public readonly BattleEffectContext Context;
        public readonly BattleEntityId Target;
        public readonly FixedPoint Amount;

        public BattleHealRequest(BattleEffectContext context, BattleEntityId target, FixedPoint amount)
        {
            Context = context;
            Target = target;
            Amount = amount;
        }
    }

    public readonly struct BattleShieldAbsorption
    {
        public readonly BattleShield Shield;
        public readonly int Amount;
        public bool Broken => Amount == Shield.Remaining;

        internal BattleShieldAbsorption(BattleShield shield, int amount)
        {
            Shield = shield;
            Amount = amount;
        }
    }

    /// <summary>每笔伤害在权威端保留完整结果。护盾明细保存扣减前的快照。</summary>
    public sealed class BattleDamageResult
    {
        public BattleDamageRequest Request { get; internal set; }
        public FixedPoint HitTime { get; internal set; }
        public BattleDamageOutcome Outcome { get; internal set; }
        public int Resistance { get; internal set; }
        public int EffectiveResistance { get; internal set; }
        public int MitigatedDamage { get; internal set; }
        public IReadOnlyList<BattleShieldAbsorption> Absorptions { get; internal set; } = Array.Empty<BattleShieldAbsorption>();
        public int ShieldAbsorbed { get; internal set; }
        public int HealthBefore { get; internal set; }
        public int HealthLost { get; internal set; }
        public int HealthAfter => HealthBefore - HealthLost;
        public int Overkill => MitigatedDamage - ShieldAbsorbed - HealthLost;
        internal System.Action ConfirmedKill;
        public bool Lethal => HealthLost > 0 && HealthAfter == 0;
    }

    public sealed class BattleHealResult
    {
        public BattleHealRequest Request { get; internal set; }
        public FixedPoint HitTime { get; internal set; }
        public bool ValidTarget { get; internal set; }
        public int HealthBefore { get; internal set; }
        public int Applied { get; internal set; }
        public int Overflow { get; internal set; }
        public int Adjusted => Applied + Overflow;
        public int HealthAfter => HealthBefore + Applied;
    }
}
