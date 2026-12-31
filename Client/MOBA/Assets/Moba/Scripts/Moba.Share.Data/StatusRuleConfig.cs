using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using Moba.Battle;

namespace Moba.Share.Data
{
    public enum BattleBlock { Move, BasicAttack, Skill }

    /// <summary>加载时编译操作限制、强制行为和优先级，净化仍只供编辑器预览。</summary>
    [Serializable, DataContract]
    public sealed class StatusRuleConfig
    {
        [DataMember(Name = "status", Order = 0, IsRequired = true)] public string Status;
        [DataMember(Name = "block", Order = 1, IsRequired = true)] public string[] Block;
        [DataMember(Name = "blockedIntent", Order = 2, IsRequired = true)] public string BlockedIntent;
        [DataMember(Name = "interrupt", Order = 3, IsRequired = true)] public string[] Interrupt;
        [DataMember(Name = "forcedBehavior", Order = 4, IsRequired = true)] public string Behavior;
        [DataMember(Name = "priority", Order = 5, IsRequired = true)] public int Priority;
        [DataMember(Name = "dispellable", Order = 6, IsRequired = true)] public bool Dispellable;
        [DataMember(Name = "blockAbilityTags", Order = 7, EmitDefaultValue = false)] public string[] BlockAbilityTags;

        // 仅供客户端显示，不编译进战斗规则。
        [DataMember(Name = "iconPath", Order = 8, EmitDefaultValue = false)] public string IconPath;
        [DataMember(Name = "presentation", Order = 9, EmitDefaultValue = false)] public PresentationBindings Presentation;

        public BattleTagContainer BlockedTags => BattleTagContainer.Parse(BlockAbilityTags, BattleTags.Ability);

        public bool Blocks(BattleOperation operation, in BattleTagContainer tags)
        {
            string kind = operation == BattleOperation.Independent ? nameof(BattleBlock.Skill) : operation.ToString();
            return Array.IndexOf(Block, kind) >= 0 || (operation is BattleOperation.Skill or BattleOperation.Independent
                && tags.HasAny(BlockedTags));
        }

        internal BattleStatusRule Compile() => new(
            Block.Contains(nameof(BattleBlock.Move)), Block.Contains(nameof(BattleBlock.BasicAttack)),
            Block.Contains(nameof(BattleBlock.Skill)), BlockedTags, Enum.Parse<BlockedIntentPolicy>(BlockedIntent),
            Interrupt.Select(key =>
            {
                var parts = key.Split('.');
                return (Enum.Parse<AbilityType>(parts[0]), Enum.Parse<AbilityPhase>(parts[1]));
            }), Priority, Enum.Parse<ForcedBehavior>(Behavior), Dispellable);

        internal static void ValidateAll(StatusRuleConfig[] rows)
        {
            var seen = new HashSet<BattleStatusKind>();
            var priorities = new Dictionary<ForcedBehavior, int>();
            foreach (var row in rows)
            {
                var status = BattleRulesConfig.Parse<BattleStatusKind>(row?.Status, "statusRules.status");
                if (!seen.Add(status))
                {
                    throw new InvalidDataException($"状态 {status} 重复。");
                }
                BattleRulesConfig.Parse<BlockedIntentPolicy>(row.BlockedIntent, $"{status}.blockedIntent");
                var force = BattleRulesConfig.Parse<ForcedBehavior>(row.Behavior, $"{status}.forcedBehavior");
                // 击退和击飞争用同一强制位移优先级，只有击退绑定水平推行。
                if (BattleStatusRule.SupportsBuff(status) && ((status is BattleStatusKind.Knockback or BattleStatusKind.Knockup) != (force == ForcedBehavior.ForcedMovement)
                    || (status == BattleStatusKind.Fear) != (force == ForcedBehavior.Fear) ||
                    (status == BattleStatusKind.Charm) != (force == ForcedBehavior.Charm) ||
                    status == BattleStatusKind.Sleep && force != ForcedBehavior.Disable))
                {
                    throw new InvalidDataException($"{status} 不支持强制行为 {force}。击退绑定推行轨迹，恐惧远离爆点，魅惑追随施法者，睡眠禁止行动。");
                }
                if (row.Priority < 0 || (row.Priority == 0) != (force == ForcedBehavior.None)
                    || (priorities.TryGetValue(force, out int priority) ? priority != row.Priority : priorities.ContainsValue(row.Priority)))
                {
                    throw new InvalidDataException($"{status} 的强制行为优先级无效。同种行为须相同，不同种须不同，None 固定为 0。");
                }
                priorities[force] = row.Priority;

                if (row.Block == null || row.Interrupt == null)
                {
                    throw new InvalidDataException($"{status} 必须提供 block 和 interrupt 列表。");
                }
                _ = row.BlockedTags;
                var values = new HashSet<string>();
                foreach (string block in row.Block)
                {
                    BattleRulesConfig.Parse<BattleBlock>(block, $"{status}.block");
                    if (!values.Add(block))
                    {
                        throw new InvalidDataException($"{status} 重复限制 {block}。");
                    }
                }
                foreach (string key in row.Interrupt)
                {
                    var parts = key?.Split('.');
                    if (parts == null || parts.Length != 2 || !values.Add(key))
                    {
                        throw new InvalidDataException($"{status} 的打断阶段 {key} 无效或重复。");
                    }
                    var type = BattleRulesConfig.Parse<AbilityType>(parts[0], $"{status}.interrupt");
                    var phase = BattleRulesConfig.Parse<AbilityPhase>(parts[1], $"{status}.interrupt");
                    if (!BattleRulesConfig.Supports(type, phase))
                    {
                        throw new InvalidDataException($"{status} 不能打断 {key}。");
                    }
                }
            }
            foreach (BattleStatusKind kind in Enum.GetValues(typeof(BattleStatusKind)))
            {
                if (!seen.Contains(kind))
                {
                    throw new InvalidDataException($"缺少状态 {kind}。");
                }
            }
        }
    }
}
