using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.Serialization;
using DE.Share.DataFramework;
using FixedNumerics;
using Moba.Battle;

namespace Moba.Share.Data
{
    [Serializable, DataContract]
    public struct AbilityShapeConfig
    {
        [DataMember(Name = "radius", Order = 0, EmitDefaultValue = false)] public double Radius;
        [DataMember(Name = "innerRadius", Order = 1, EmitDefaultValue = false)] public double InnerRadius;
        [DataMember(Name = "width", Order = 2, EmitDefaultValue = false)] public double Width;
        [DataMember(Name = "angleDegrees", Order = 3, EmitDefaultValue = false)] public double AngleDegrees;
        [DataMember(Name = "distance", Order = 4, EmitDefaultValue = false)] public double Distance;

        internal void Validate(AbilityIndicatorType type, double castRange)
        {
            bool circle = type is AbilityIndicatorType.SelfCircle or AbilityIndicatorType.GroundCircle or AbilityIndicatorType.PlacementCircle;
            bool sector = type == AbilityIndicatorType.Sector;
            bool strip = type is AbilityIndicatorType.DirectionArrow or AbilityIndicatorType.Rectangle
                or AbilityIndicatorType.ReturnArrow or AbilityIndicatorType.Knockback;
            Check("作用半径", Radius, circle);
            Check("完整宽度", Width, strip);
            Check("扇形夹角", AngleDegrees, sector);
            Check("击退距离", Distance, type == AbilityIndicatorType.Knockback);
            if (AngleDegrees > 360)
            {
                throw new InvalidDataException("扇形夹角不能超过 360 度。");
            }
            if (InnerRadius != 0 && (!AbilityConfig.ValidNumber(InnerRadius) || !(circle || sector)
                || InnerRadius >= (sector ? castRange : Radius)))
            {
                throw new InvalidDataException("内圈半径只适用于圆形或扇形，须为小于外圈半径的正数，最多四位小数。");
            }
        }

        private static void Check(string label, double value, bool required)
        {
            if (!required && value != 0)
            {
                throw new InvalidDataException($"当前指示器不使用{label}，请显式清零。");
            }
            if (required && (!AbilityConfig.ValidNumber(value) || value == 0))
            {
                throw new InvalidDataException($"{label}须为正数，最多四位小数。");
            }
        }

        internal AbilityShape Build() => new((FixedPoint)Radius, (FixedPoint)InnerRadius, (FixedPoint)Width,
            (FixedPoint)AngleDegrees, (FixedPoint)Distance);
    }

    /// <summary>只保存客户端 Cue 标识。表现引用不进入战斗定义和逻辑摘要。</summary>
    [Serializable, DataContract]
    public sealed class PresentationBindings
    {
        [DataMember(Name = "windup", EmitDefaultValue = false)] public string Windup;
        [DataMember(Name = "commit", EmitDefaultValue = false)] public string Commit;
        [DataMember(Name = "recovery", EmitDefaultValue = false)] public string Recovery;
        [DataMember(Name = "abort", EmitDefaultValue = false)] public string Abort;
        [DataMember(Name = "active", EmitDefaultValue = false)] public string Active;
        [DataMember(Name = "hit", EmitDefaultValue = false)] public string Hit;
        [DataMember(Name = "destroy", EmitDefaultValue = false)] public string Destroy;
        [DataMember(Name = "refresh", EmitDefaultValue = false)] public string Refresh;
        [DataMember(Name = "remove", EmitDefaultValue = false)] public string Remove;
        [DataMember(Name = "land", EmitDefaultValue = false)] public string Land;
    }

    /// <summary>技能静态配置。施法距离用米，时长用秒，充能上限为 0 表示不使用充能。</summary>
    [Serializable, DataContract]
    public sealed class ChargeConfig
    {
        [DataMember(Name = "maxDuration", Order = 0, IsRequired = true)] public double MaxDuration;
        [DataMember(Name = "minCastRange", Order = 1, IsRequired = true)] public double MinCastRange;
        [DataMember(Name = "autoRelease", Order = 2)] public bool AutoRelease;
    }

    [Serializable, DataContract]
    [JsonConfig("Ability", Key = nameof(Id))]
    public sealed partial class AbilityConfig
    {
        [DataMember(Name = "id", Order = 0, IsRequired = true)] public int Id;
        [DataMember(Name = "name", Order = 1, IsRequired = true)] public string Name;
        [DataMember(Name = "description", Order = 2, IsRequired = true)] public string Description;
        [DataMember(Name = "targetType", Order = 3, IsRequired = true)] public string TargetType;
        [DataMember(Name = "inputMode", Order = 4, IsRequired = true)] public string InputMode;
        [DataMember(Name = "indicatorType", Order = 5, IsRequired = true)] public string IndicatorType;
        [DataMember(Name = "outOfRangePolicy", Order = 6, IsRequired = true)] public string OutOfRangePolicy;
        [DataMember(Name = "castRange", Order = 7, IsRequired = true)] public double CastRange;
        [DataMember(Name = "manaCost", Order = 8, IsRequired = true)] public int ManaCost;
        [DataMember(Name = "cooldownSeconds", Order = 9, IsRequired = true)] public double CooldownSeconds;
        [DataMember(Name = "castPointSeconds", Order = 10, IsRequired = true)] public double CastPointSeconds;
        [DataMember(Name = "recoverySeconds", Order = 11, IsRequired = true)] public double RecoverySeconds;
        [DataMember(Name = "maxCharges", Order = 12, IsRequired = true)] public int MaxCharges;
        [DataMember(Name = "rechargeSeconds", Order = 13, IsRequired = true)] public double RechargeSeconds;
        [DataMember(Name = "conflict", Order = 14, EmitDefaultValue = false)] public AbilityConflictConfig Conflict;
        [DataMember(Name = "shape", Order = 15, EmitDefaultValue = false)] public AbilityShapeConfig Shape;
        [DataMember(Name = "tags", Order = 16, EmitDefaultValue = false)] public string[] Tags;

        public AbilityCastTiming ManaCostTiming;
        public AbilityCastTiming CooldownStartTiming;

        [DataMember(Name = "manaCostTiming", Order = 17)]
        private string ManaCostTimingName
        {
            get => ManaCostTiming.ToString();
            set => ManaCostTiming = BattleRulesConfig.Parse<AbilityCastTiming>(value, "manaCostTiming");
        }

        [DataMember(Name = "cooldownStartTiming", Order = 18)]
        private string CooldownStartTimingName
        {
            get => CooldownStartTiming.ToString();
            set => CooldownStartTiming = BattleRulesConfig.Parse<AbilityCastTiming>(value, "cooldownStartTiming");
        }

        [DataMember(Name = "graph", Order = 19, EmitDefaultValue = false)] public AbilityGraphConfig Graph;

        [DataMember(Name = "presentation", Order = 20, EmitDefaultValue = false)] public PresentationBindings Presentation;

        [DataMember(Name = "attackType", Order = 21, EmitDefaultValue = false)] public string AttackType;
        [DataMember(Name = "charge", Order = 22, EmitDefaultValue = false)] public ChargeConfig Charge;
        [DataMember(Name = "passiveBuffId", Order = 23, EmitDefaultValue = false)] public int PassiveBuffId;
        public bool IsBasicAttack => AttackType != null;

        public BattleTagContainer ResolveTags() => BattleTagContainer.Parse(Tags, BattleTags.Ability);

        partial void ValidateConfig()
        {
            if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Description))
            {
                throw new InvalidDataException("技能名称和描述不能为空。");
            }
            var target = AbilityOperationOptions.Validate(this);
            if (IsBasicAttack)
            {
                BattleRulesConfig.Parse<BasicAttackType>(AttackType, "attackType");
                if (Graph == null || target != AbilityTargetType.Enemy || InputMode != nameof(AbilityInputMode.SelectTarget) ||
                    IndicatorType != nameof(AbilityIndicatorType.None) || OutOfRangePolicy != nameof(AbilityOutOfRangePolicy.Chase))
                {
                    throw new InvalidDataException("普攻需要节点图、Enemy 目标、SelectTarget、None 指示器及 Chase 策略。");
                }
                if (CastRange != 0 || CastPointSeconds != 0 || CooldownSeconds != 0 || ManaCost != 0 || MaxCharges != 0)
                {
                    throw new InvalidDataException("普攻射程、前摇和攻击间隔读取英雄属性，技能数值及消耗、充能须为零。");
                }
            }
            else if (!ValidNumber(CastRange) || (target == AbilityTargetType.Self ? CastRange != 0 : CastRange == 0))
            {
                throw new InvalidDataException("自身技能距离必须为 0，其他技能距离必须为正数（米），最多四位小数。");
            }
            Shape.Validate(Enum.Parse<AbilityIndicatorType>(IndicatorType), CastRange);
            if (ManaCost < 0)
            {
                throw new InvalidDataException("技能法力消耗不能为负数。");
            }
            if (!ValidNumber(CooldownSeconds) || !ValidNumber(CastPointSeconds) || !ValidNumber(RecoverySeconds) || !ValidNumber(RechargeSeconds))
            {
                throw new InvalidDataException("冷却、前摇、后摇和充能时间必须为非负数（秒），最多四位小数。");
            }
            if ((InputMode == nameof(AbilityInputMode.Charge)) != (Charge != null) ||
                Charge != null && (target != AbilityTargetType.Point || OutOfRangePolicy != nameof(AbilityOutOfRangePolicy.ClampToRange) ||
                    !ValidNumber(Charge.MaxDuration) || Charge.MaxDuration == 0 || !ValidNumber(Charge.MinCastRange) ||
                    Charge.MinCastRange > CastRange || CastPointSeconds != 0 ||
                    ManaCostTiming != AbilityCastTiming.WindupEnd || CooldownStartTiming != AbilityCastTiming.WindupEnd))
            {
                throw new InvalidDataException("蓄力技能需要有效的蓄力时间、最小射程、落点裁剪和零前摇，释放时扣蓝并起冷却。");
            }
            if (MaxCharges < 0 || (MaxCharges > 0) != (RechargeSeconds > 0) ||
                MaxCharges > 0 && (MaxCharges * RechargeSeconds > int.MaxValue / 10000.0 ||
                    ManaCostTiming != AbilityCastTiming.WindupEnd || CooldownStartTiming != AbilityCastTiming.WindupEnd))
            {
                throw new InvalidDataException("充能层数和每层恢复时间须同时为 0 或同时为正数。");
            }
            var tags = ResolveTags();
            if (tags.HasTag(BattleTags.Ability_Skill_Charge) && InputMode != nameof(AbilityInputMode.Charge)
                || tags.HasTag(BattleTags.Ability_Skill_Toggle) && InputMode != nameof(AbilityInputMode.Toggle))
            {
                throw new InvalidDataException("Charge 和 Toggle 标签必须与输入方式匹配。");
            }
            Conflict?.Validate(this, tags);
            // 独立配置在加载完整个数据目录后解析，单文件保存也必须有有效的引用。
            bool needsDefinitions = false;
            foreach (var node in Graph?.Nodes ?? Array.Empty<AbilityNodeConfig>())
            {
                switch (node?.Type)
                {
                    case nameof(AbilityNodeKind.CreateLink):
                    case nameof(AbilityNodeKind.CreateBuff):
                    case nameof(AbilityNodeKind.ReadBuff):
                    case nameof(AbilityNodeKind.RemoveBuff):
                        if (node.BuffId <= 0) throw new InvalidDataException($"节点 {node.Id} 必须指定 buffId。");
                        break;
                    case nameof(AbilityNodeKind.CreateProjectile):
                        if (node.ProjectileId <= 0) throw new InvalidDataException($"节点 {node.Id} 必须指定 projectileId。");
                        break;
                    case nameof(AbilityNodeKind.CreateArea):
                        if (node.AreaId <= 0) throw new InvalidDataException($"节点 {node.Id} 必须指定 areaId。");
                        break;
                    default:
                        continue;
                }
                needsDefinitions = true;
            }
            if (!needsDefinitions) Graph?.Build(this, null, null);
        }

        internal static bool ValidNumber(double value) =>
            value >= 0 && value <= int.MaxValue / 10000.0 && Math.Round(value, 4) == value;

        public Ability CreateAbility(IReadOnlyDictionary<int, BuffGraphDefinition> buffs, SkillObjectDefinitions objects)
        {
            BuffGraphDefinition Resolve(int id)
            {
                if (!buffs.TryGetValue(id, out var definition))
                {
                    throw new InvalidDataException($"技能 {Id} 引用了不存在的 Buff {id}。");
                }
                return definition;
            }

            var passive = PassiveBuffId == 0 ? null : Resolve(PassiveBuffId);
            if (passive != null && !passive.Passive)
                throw new InvalidDataException($"技能 {Id} 的被动 {PassiveBuffId} 需要标记为技能被动。");
            var trigger = InputMode switch
            {
                nameof(AbilityInputMode.Hold) => AbilityInputTrigger.Hold,
                nameof(AbilityInputMode.Charge) => AbilityInputTrigger.Charge,
                _ => AbilityInputTrigger.Instant
            };
            return new Ability(Id, Enum.Parse<AbilityTargetType>(TargetType), Enum.Parse<AbilityOutOfRangePolicy>(OutOfRangePolicy),
                trigger, (FixedPoint)CastRange, ManaCost, (FixedPoint)CooldownSeconds, (FixedPoint)CastPointSeconds,
                (FixedPoint)RecoverySeconds, MaxCharges, (FixedPoint)RechargeSeconds, Shape.Build(), ResolveTags(), Graph?.Build(this, Resolve, objects),
                ManaCostTiming, CooldownStartTiming, IsBasicAttack ? Enum.Parse<BasicAttackType>(AttackType) : null,
                (FixedPoint)(Charge?.MaxDuration ?? 0), (FixedPoint)(Charge?.MinCastRange ?? 0), Charge?.AutoRelease ?? false, passive);
        }
    }
}
