using FixedNumerics;

namespace Moba.Battle
{
    public enum AbilitySlot { Skill1 = 1, Skill2, Skill3 }

    public enum AbilityTargetType { Self, Direction, Point, Enemy, Ally, EnemyPair }

    /// <summary>共享的只读技能定义。距离用米，时长用秒。名称和描述由表现层按 Id 查询。</summary>
    public sealed class Ability
    {
        public int Id { get; }
        public AbilityTargetType TargetType { get; }
        public FixedPoint CastRange { get; }
        public int ManaCost { get; }
        public FixedPoint CooldownSeconds { get; }
        public FixedPoint CastPointSeconds { get; }
        public FixedPoint RecoverySeconds { get; }
        public int MaxCharges { get; }
        public FixedPoint RechargeSeconds { get; }

        public Ability(int id, AbilityTargetType targetType, FixedPoint castRange, int manaCost, FixedPoint cooldownSeconds,
            FixedPoint castPointSeconds, FixedPoint recoverySeconds, int maxCharges, FixedPoint rechargeSeconds)
        {
            Id = id;
            TargetType = targetType;
            CastRange = castRange;
            ManaCost = manaCost;
            CooldownSeconds = cooldownSeconds;
            CastPointSeconds = castPointSeconds;
            RecoverySeconds = recoverySeconds;
            MaxCharges = maxCharges;
            RechargeSeconds = rechargeSeconds;
        }
    }
}
