using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using DE.Share.DataFramework;
using FixedNumerics;
using Moba.Battle;

namespace Moba.Share.Data
{
    [Serializable, DataContract]
    [JsonConfig("BattleRules", Singleton = true)]
    public sealed partial class BattleRulesConfig
    {
        [DataMember(Name = "intentRules", Order = 0, IsRequired = true)] public IntentRuleConfig[] IntentRules;
        [DataMember(Name = "actionRules", Order = 1, IsRequired = true)] public ActionRuleConfig[] ActionRules;
        [DataMember(Name = "statusRules", Order = 2, IsRequired = true)] public StatusRuleConfig[] StatusRules;
        [DataMember(Name = "basicAttackAcquireRange", Order = 3, IsRequired = true)] public double BasicAttackAcquireRange;
        [DataMember(Name = "chaseRepathInterval", Order = 4, IsRequired = true)] public double ChaseRepathInterval;
        [DataMember(Name = "chaseRepathDistance", Order = 5, IsRequired = true)] public double ChaseRepathDistance;

        internal static T Parse<T>(string value, string field) where T : struct, Enum
        {
            if (value == null || !Enum.IsDefined(typeof(T), value))
            {
                throw new InvalidDataException($"{field} 的取值无效（{value ?? "缺失"}）。");
            }
            return Enum.Parse<T>(value);
        }

        private static void ValidatePositive(double value, string field)
        {
            if (!(value > 0 && value <= int.MaxValue / 10000.0) || Math.Round(value, 4) != value)
            {
                throw new InvalidDataException($"{field}必须为正数，最多四位小数且不能超出定点范围。");
            }
        }

        partial void ValidateConfig()
        {
            ValidatePositive(BasicAttackAcquireRange, "普攻自动选敌半径（米）");
            ValidatePositive(ChaseRepathInterval, "追击重规划间隔（秒）");
            ValidatePositive(ChaseRepathDistance, "追击重规划位移（米）");
            if (IntentRules == null || ActionRules == null || StatusRules == null)
            {
                throw new InvalidDataException("意图、动作和状态规则表不能为空。");
            }

            var intents = new HashSet<BattleIntentKind>();
            foreach (var row in IntentRules)
            {
                var kind = Parse<BattleIntentKind>(row?.Current, "intentRules.current");
                if (!intents.Add(kind))
                {
                    throw new InvalidDataException($"重复的意图行 {kind}。");
                }
                row.Resolve(null);
            }
            foreach (BattleIntentKind kind in Enum.GetValues(typeof(BattleIntentKind)))
            {
                if (!intents.Contains(kind))
                {
                    throw new InvalidDataException($"缺少意图行 {kind}。");
                }
            }

            var actions = new HashSet<(AbilityType, AbilityPhase)>();
            foreach (var row in ActionRules)
            {
                var type = Parse<AbilityType>(row?.AbilityType, "actionRules.abilityType");
                var phase = Parse<AbilityPhase>(row.Phase, "actionRules.phase");
                if (!Supports(type, phase) || !actions.Add((type, phase)))
                {
                    throw new InvalidDataException($"无效或重复的动作行 {type}.{phase}。");
                }
                row.Resolve(null);
            }
            foreach (AbilityType type in Enum.GetValues(typeof(AbilityType)))
            {
                foreach (AbilityPhase phase in Enum.GetValues(typeof(AbilityPhase)))
                {
                    if (Supports(type, phase) && !actions.Contains((type, phase)))
                    {
                        throw new InvalidDataException($"缺少动作行 {type}.{phase}。");
                    }
                }
            }

            StatusRuleConfig.ValidateAll(StatusRules);
        }

        internal static bool Supports(AbilityType type, AbilityPhase phase) =>
            type == AbilityType.Skill || phase is AbilityPhase.Windup or AbilityPhase.Recovery;

        public BattleRuleRow<BattleIntentConflict> Intent(BattleIntentKind kind) =>
            IntentRules.Single(row => row.Current == kind.ToString()).Resolve(null);

        public BattleActionRule Action(AbilityType type, AbilityPhase phase) =>
            ActionRules.Single(row => row.AbilityType == type.ToString() && row.Phase == phase.ToString()).Resolve(null);

        public AbilityConflictRules CompileSkill(AbilityConfig skill)
        {
            var conflict = skill.Conflict;
            var intent = Intent(skill.IsBasicAttack ? BattleIntentKind.BasicAttack : BattleIntentKind.Skill);
            if (conflict?.IntentOverrides != null)
            {
                intent = conflict.IntentOverrides.Resolve(intent);
            }

            var actions = new Dictionary<AbilityPhase, BattleActionRule>();
            foreach (var phase in AbilityConflictConfig.Phases(skill))
            {
                var action = Action(skill.IsBasicAttack ? AbilityType.BasicAttack : AbilityType.Skill, phase);
                if (conflict?.ActionOverrides != null)
                {
                    action = conflict.ActionOverrides.Resolve(action);
                }
                var specific = conflict?.PhaseOverrides?.SingleOrDefault(row => row.Phase == phase.ToString());
                actions.Add(phase, specific?.Resolve(action) ?? action);
            }
            return new AbilityConflictRules(conflict?.Group ?? AbilityActivationGroup.Exclusive,
                intent, actions);
        }

        public BattleConflictRules Compile(IEnumerable<AbilityConfig> skills) =>
            new(Intent(BattleIntentKind.None), skills.ToDictionary(skill => skill.Id, CompileSkill),
                StatusRules.ToDictionary(row => Enum.Parse<BattleStatusKind>(row.Status), row => row.Compile()),
                (FixedPoint)BasicAttackAcquireRange, (FixedPoint)ChaseRepathInterval, (FixedPoint)ChaseRepathDistance);
    }

    [Serializable, DataContract]
    public sealed class IntentRuleConfig
    {
        [DataMember(Name = "current", Order = 0, EmitDefaultValue = false)] public string Current;
        [DataMember(Name = "move", Order = 1, EmitDefaultValue = false)] public string Move;
        [DataMember(Name = "basicAttack", Order = 2, EmitDefaultValue = false)] public string BasicAttack;
        [DataMember(Name = "skill", Order = 3, EmitDefaultValue = false)] public string Skill;
        [DataMember(Name = "independent", Order = 4, EmitDefaultValue = false)] public string Independent;

        public static bool Supports(BattleOperation operation, BattleIntentConflict value) => operation switch
        {
            BattleOperation.Move or BattleOperation.Independent => value != BattleIntentConflict.Replace,
            _ => value is BattleIntentConflict.Replace or BattleIntentConflict.Reject
        };

        public string this[BattleOperation operation] => operation switch
        {
            BattleOperation.Move => Move,
            BattleOperation.BasicAttack => BasicAttack,
            BattleOperation.Skill => Skill,
            BattleOperation.Independent => Independent,
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

        internal BattleRuleRow<BattleIntentConflict> Resolve(BattleRuleRow<BattleIntentConflict>? parent)
        {
            BattleIntentConflict Get(BattleOperation op)
            {
                string value = this[op];
                if (parent.HasValue && (value == null || value == "Inherit"))
                {
                    return parent.Value[op];
                }
                var result = BattleRulesConfig.Parse<BattleIntentConflict>(value, $"意图 {Current ?? "Skill"}.{op}");
                if (!Supports(op, result))
                {
                    throw new InvalidDataException($"意图 {Current ?? "Skill"}.{op} 不支持 {value}。");
                }
                return result;
            }
            return new(Get(BattleOperation.Move), Get(BattleOperation.BasicAttack),
                Get(BattleOperation.Skill), Get(BattleOperation.Independent));
        }
    }

    [Serializable, DataContract]
    public sealed class ActionRuleConfig
    {
        [DataMember(Name = "abilityType", Order = 0, EmitDefaultValue = false)] public string AbilityType;
        [DataMember(Name = "phase", Order = 1, EmitDefaultValue = false)] public string Phase;
        [DataMember(Name = "move", Order = 2, EmitDefaultValue = false)] public string Move;
        [DataMember(Name = "basicAttack", Order = 3, EmitDefaultValue = false)] public string BasicAttack;
        [DataMember(Name = "skill", Order = 4, EmitDefaultValue = false)] public string Skill;
        [DataMember(Name = "independent", Order = 5, EmitDefaultValue = false)] public string Independent;
        [DataMember(Name = "existingMovement", Order = 6, EmitDefaultValue = false)] public string ExistingMovement;

        public string this[BattleOperation operation] => operation switch
        {
            BattleOperation.Move => Move,
            BattleOperation.BasicAttack => BasicAttack,
            BattleOperation.Skill => Skill,
            BattleOperation.Independent => Independent,
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

        internal BattleActionRule Resolve(BattleActionRule? parent)
        {
            T Get<T>(string field, string value, T? fallback) where T : struct, Enum =>
                fallback.HasValue && (value == null || value == "Inherit") ? fallback.Value
                    : BattleRulesConfig.Parse<T>(value, $"动作 {AbilityType ?? "Skill"}.{Phase ?? "通用"}.{field}");
            BattleActionConflict Cell(BattleOperation op) => Get(op.ToString(), this[op], parent?.Incoming[op]);
            return new BattleActionRule(new BattleRuleRow<BattleActionConflict>(
                Cell(BattleOperation.Move), Cell(BattleOperation.BasicAttack),
                Cell(BattleOperation.Skill), Cell(BattleOperation.Independent)),
                Get("existingMovement", ExistingMovement, parent?.ExistingMovement));
        }
    }
}
