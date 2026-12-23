using System;
using System.IO;
using System.Runtime.Serialization;
using DE.Share.DataFramework;
using FixedNumerics;
using Moba.Battle;

namespace Moba.Share.Data
{
    /// <summary>技能静态配置。施法距离用米，时长用秒，充能上限为 0 表示不使用充能。</summary>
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

        partial void ValidateConfig()
        {
            if (Id == Ability.MeleeBasicAttack.Id || Id == Ability.RangedBasicAttack.Id)
                throw new InvalidDataException($"技能 ID {Id} 已由内置普攻占用。");
            if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Description))
                throw new InvalidDataException("技能名称和描述不能为空。");
            var target = AbilityOperationOptions.Validate(this);
            if (!ValidNumber(CastRange) || (target == AbilityTargetType.Self ? CastRange != 0 : CastRange == 0))
                throw new InvalidDataException("自身技能距离必须为 0，其他技能距离必须为正数（米），最多四位小数。");
            if (ManaCost < 0)
                throw new InvalidDataException("技能法力消耗不能为负数。");
            if (!ValidNumber(CooldownSeconds) || !ValidNumber(CastPointSeconds) || !ValidNumber(RecoverySeconds) || !ValidNumber(RechargeSeconds))
                throw new InvalidDataException("冷却、前摇、后摇和充能时间必须为非负数（秒），最多四位小数。");
            if (MaxCharges < 0 || (MaxCharges > 0) != (RechargeSeconds > 0))
                throw new InvalidDataException("充能层数和每层恢复时间须同时为 0 或同时为正数。");
            Conflict?.Validate(this);
        }

        private static bool ValidNumber(double value) =>
            value >= 0 && value <= int.MaxValue / 10000.0 && Math.Round(value, 4) == value;

        internal Ability CreateAbility()
        {
            var trigger = InputMode switch
            {
                nameof(AbilityInputMode.Hold) => AbilityInputTrigger.Hold,
                nameof(AbilityInputMode.Charge) => AbilityInputTrigger.Charge,
                _ => AbilityInputTrigger.Instant
            };
            return new Ability(Id, Enum.Parse<AbilityTargetType>(TargetType), Enum.Parse<AbilityOutOfRangePolicy>(OutOfRangePolicy),
                trigger, (FixedPoint)CastRange, ManaCost, (FixedPoint)CooldownSeconds, (FixedPoint)CastPointSeconds,
                (FixedPoint)RecoverySeconds, MaxCharges, (FixedPoint)RechargeSeconds);
        }
    }
}
