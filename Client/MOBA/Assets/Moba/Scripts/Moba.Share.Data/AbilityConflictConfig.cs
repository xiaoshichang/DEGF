using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using Moba.Battle;

namespace Moba.Share.Data
{
    [Serializable, DataContract]
    public sealed class AbilityConflictConfig
    {
        public const string TagPrefix = "Ability.Skill.";
        [DataMember(Name = "activationGroup", Order = 0, EmitDefaultValue = false)] public string ActivationGroup;
        [DataMember(Name = "tags", Order = 1, EmitDefaultValue = false)] public string[] Tags;
        [DataMember(Name = "intentOverrides", Order = 2, EmitDefaultValue = false)] public IntentRuleConfig IntentOverrides;
        [DataMember(Name = "actionOverrides", Order = 3, EmitDefaultValue = false)] public ActionRuleConfig ActionOverrides;
        [DataMember(Name = "phaseOverrides", Order = 4, EmitDefaultValue = false)] public ActionRuleConfig[] PhaseOverrides;

        public AbilityActivationGroup Group => ActivationGroup == null ? AbilityActivationGroup.Exclusive
            : BattleRulesConfig.Parse<AbilityActivationGroup>(ActivationGroup, "activationGroup");

        public AbilityTag TagMask
        {
            get
            {
                var result = AbilityTag.None;
                foreach (string name in Tags ?? Array.Empty<string>())
                {
                    if (name == null || !name.StartsWith(TagPrefix, StringComparison.Ordinal))
                        throw new InvalidDataException($"未注册的技能标签 {name}。");
                    var tag = BattleRulesConfig.Parse<AbilityTag>(name.Substring(TagPrefix.Length), "tags");
                    if (tag == AbilityTag.None || (result & tag) != 0)
                        throw new InvalidDataException($"无效或重复的技能标签 {name}。");
                    result |= tag;
                }
                return result;
            }
        }

        public static IEnumerable<AbilityPhase> Phases(AbilityConfig skill)
        {
            if (skill.Conflict?.Group == AbilityActivationGroup.Independent) yield break;
            var tags = skill.Conflict?.TagMask ?? AbilityTag.None;
            if (skill.CastPointSeconds > 0) yield return AbilityPhase.Windup;
            if (skill.InputMode == nameof(AbilityInputMode.Hold)) yield return AbilityPhase.Holding;
            if (skill.InputMode == nameof(AbilityInputMode.Charge)) yield return AbilityPhase.Charging;
            if ((tags & AbilityTag.Channel) != 0) yield return AbilityPhase.Channeling;
            if ((tags & AbilityTag.Displacement) != 0) yield return AbilityPhase.Dashing;
            if (skill.RecoverySeconds > 0) yield return AbilityPhase.Recovery;
        }

        internal void Validate(AbilityConfig skill)
        {
            var tags = TagMask;
            if ((tags & AbilityTag.Charge) != 0 && skill.InputMode != nameof(AbilityInputMode.Charge)
                || (tags & AbilityTag.Toggle) != 0 && skill.InputMode != nameof(AbilityInputMode.Toggle))
                throw new InvalidDataException("Charge 和 Toggle 标签必须与输入方式匹配。");
            if (Group == AbilityActivationGroup.Independent)
            {
                if (skill.TargetType != nameof(AbilityTargetType.Self)
                    || skill.InputMode is not (nameof(AbilityInputMode.Tap) or nameof(AbilityInputMode.Toggle))
                    || skill.OutOfRangePolicy != nameof(AbilityOutOfRangePolicy.Reject)
                    || skill.CastPointSeconds != 0 || skill.RecoverySeconds != 0
                    || (tags & (AbilityTag.Displacement | AbilityTag.Channel)) != 0)
                    throw new InvalidDataException("独立能力仅支持无前后摇、无引导和位移的自身点击或开关，超距策略须为 Reject。");
                if (IntentOverrides != null || ActionOverrides != null || PhaseOverrides?.Length > 0)
                    throw new InvalidDataException("独立能力不占意图槽和动作阶段，不能配置冲突覆盖。");
            }

            if (IntentOverrides?.Current != null || ActionOverrides?.Phase != null || ActionOverrides?.AbilityType != null)
                throw new InvalidDataException("技能通用覆盖不能指定 current、abilityType 或 phase。");
            // 用一行非空的父规则检查显式单元格，继承值在装配全局配置时解析。
            IntentOverrides?.Resolve(default(BattleRuleRow<BattleIntentConflict>));
            ActionOverrides?.Resolve(default(BattleActionRule));
            var available = new HashSet<AbilityPhase>(Phases(skill));
            foreach (var row in PhaseOverrides ?? Array.Empty<ActionRuleConfig>())
            {
                var phase = BattleRulesConfig.Parse<AbilityPhase>(row?.Phase, "phaseOverrides.phase");
                if (row.AbilityType != null || !available.Remove(phase))
                    throw new InvalidDataException($"阶段 {phase} 重复、与技能不匹配或指定了 abilityType。");
                row.Resolve(default(BattleActionRule));
            }
        }
    }
}
