using FixedNumerics;

namespace Moba.Battle
{
    public enum AbilitySlot { BasicAttack = 0, Skill1 = 1, Skill2, Skill3 }

    public enum AbilityType { BasicAttack, Skill }

    public enum AbilityActivationPolicy { Once, Repeat }

    /// <summary>固定施法流程的结算时机。未指定时沿用前摇结束。</summary>
    public enum AbilityCastTiming { WindupEnd, WindupStart }

    public enum AbilityInputTrigger { Instant, Hold, Charge }

    public enum BasicAttackType { Melee, Ranged }

    public enum AbilityTargetType { Self, Direction, Point, Enemy, Ally, EnemyPair }

    public enum AbilityOutOfRangePolicy { Reject, Chase, ClampToRange }

    /// <summary>作用范围的静态尺寸。距离以米为单位，宽度和角度均为完整跨度。</summary>
    public readonly struct AbilityShape
    {
        public readonly FixedPoint Radius, InnerRadius, Width, AngleDegrees, Distance;
        internal readonly FixedPoint HalfAngleCos;

        public AbilityShape(FixedPoint radius, FixedPoint innerRadius, FixedPoint width, FixedPoint angleDegrees, FixedPoint distance)
        {
            Radius = radius;
            InnerRadius = innerRadius;
            Width = width;
            AngleDegrees = angleDegrees;
            HalfAngleCos = (FixedPoint)System.Math.Round(System.Math.Cos((double)angleDegrees.ToDecimal() * System.Math.PI / 360), 4);
            Distance = distance;
        }
    }

    /// <summary>双端共享只读定义。普攻的有效射程、前摇和攻击间隔由 AbilitySpec 读取所属单位属性。</summary>
    public sealed class Ability
    {
        public int Id { get; }
        public BattleTagContainer Tags { get; }
        public AbilityType Type { get; }
        public BasicAttackType? AttackType { get; }
        public AbilityActivationPolicy ActivationPolicy { get; }
        public AbilityInputTrigger InputTrigger { get; }
        public AbilityTargetType TargetType { get; }
        public AbilityOutOfRangePolicy OutOfRangePolicy { get; }
        public FixedPoint CastRange { get; }
        public AbilityShape Shape { get; }
        public AbilityGraphDefinition Graph { get; }
        public BuffGraphDefinition PassiveBuff { get; }

        internal BuffGraphDefinition FindBuff(int id, out BuffLifetimeBinding binding)
        {
            if (PassiveBuff?.Id == id)
            {
                binding = BuffLifetimeBinding.Ability;
                return PassiveBuff;
            }
            var node = Graph?.FindBuff(id) ?? PassiveBuff?.FindBuff(id);
            binding = node?.Binding ?? default;
            return node?.Buff;
        }
        public int ManaCost { get; }
        public AbilityCastTiming ManaCostTiming { get; }
        public AbilityCastTiming CooldownStartTiming { get; }
        public FixedPoint CooldownSeconds { get; }
        public FixedPoint CastPointSeconds { get; }
        public FixedPoint RecoverySeconds { get; }
        public int MaxCharges { get; }
        public FixedPoint RechargeSeconds { get; }
        public FixedPoint MaxChargeDuration { get; }
        public FixedPoint MinCastRange { get; }
        public bool AutoRelease { get; }

        public FixedPoint ChargeRatio(FixedPoint seconds) =>
            FixedMath.Min(FixedMath.Max(seconds, 0), MaxChargeDuration) / MaxChargeDuration;

        public FixedPoint RangeAt(FixedPoint seconds) =>
            MinCastRange + (CastRange - MinCastRange) * ChargeRatio(seconds);

        public Ability(int id, AbilityTargetType targetType, AbilityOutOfRangePolicy outOfRangePolicy, AbilityInputTrigger inputTrigger,
            FixedPoint castRange, int manaCost, FixedPoint cooldownSeconds,
            FixedPoint castPointSeconds, FixedPoint recoverySeconds, int maxCharges, FixedPoint rechargeSeconds, AbilityShape shape,
            BattleTagContainer tags, AbilityGraphDefinition graph = null,
            AbilityCastTiming manaCostTiming = AbilityCastTiming.WindupEnd, AbilityCastTiming cooldownStartTiming = AbilityCastTiming.WindupEnd,
            BasicAttackType? attackType = null, FixedPoint maxChargeDuration = default,
            FixedPoint minCastRange = default, bool autoRelease = false, BuffGraphDefinition passiveBuff = null)
        {
            Id = id;
            AttackType = attackType;
            Type = attackType.HasValue ? AbilityType.BasicAttack : AbilityType.Skill;
            ActivationPolicy = attackType.HasValue ? AbilityActivationPolicy.Repeat : AbilityActivationPolicy.Once;
            InputTrigger = inputTrigger;
            TargetType = targetType;
            OutOfRangePolicy = outOfRangePolicy;
            CastRange = castRange;
            Shape = shape;
            Tags = tags;
            Graph = graph;
            PassiveBuff = passiveBuff;
            ManaCost = manaCost;
            ManaCostTiming = manaCostTiming;
            CooldownStartTiming = cooldownStartTiming;
            CooldownSeconds = cooldownSeconds;
            CastPointSeconds = castPointSeconds;
            RecoverySeconds = recoverySeconds;
            MaxCharges = maxCharges;
            RechargeSeconds = rechargeSeconds;
            MaxChargeDuration = maxChargeDuration;
            MinCastRange = minCastRange;
            AutoRelease = autoRelease;
        }
    }
}
