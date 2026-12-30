using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FixedNumerics;
using Moba.Battle;

namespace Moba.Share.Data
{
    /// <summary>双端各加载一次。将可编辑的配置转换为战斗库的只读定义，局内不访问 JSON。</summary>
    public sealed class BattleConfig
    {
        public IReadOnlyDictionary<int, HeroConfig> Heroes { get; }
        public IReadOnlyDictionary<int, AbilityConfig> Abilities { get; }
        public IReadOnlyDictionary<int, BuffConfig> Buffs { get; }
        public IReadOnlyDictionary<string, StatusRuleConfig> StatusRules { get; }
        public IReadOnlyDictionary<int, HeroDefinition> Definitions { get; }

        public BattleConfig() : this(null)
        {
        }

        public BattleConfig(string dataRoot)
        {
            Buffs = BuffConfigLoader.LoadAll(dataRoot);
            var buffDefinitions = BuffConfig.CompileAll(Buffs);
            Abilities = AbilityConfigLoader.LoadAll(dataRoot);
            var config = BattleRulesConfigLoader.Load(dataRoot);
            var rules = config.Compile(Abilities.Values);
            StatusRules = config.StatusRules.ToDictionary(row => row.Status);
            Heroes = HeroConfigLoader.LoadAll(dataRoot);
            var definitions = new SortedList<int, HeroDefinition>();
            var abilities = CompileAbilities(Abilities, Buffs, buffDefinitions, out var overrides);
            foreach (var hero in Heroes.Values)
            {
                string error = hero.ValidateAbilityReferences(Abilities);
                if (error != null)
                {
                    throw new InvalidDataException(error);
                }

                var a = hero.Attributes;
                var attributes = BattleEntityAttributeValues.FromConfig(a.MaxHealth, a.MaxMana, a.AttackDamage, a.AbilityPower, a.Armor, a.MagicResist,
                    a.MoveSpeed, a.AttackRange, a.AttackIntervalSeconds, a.AttackWindupSeconds, a.CollisionRadius);
                Ability Resolve(AbilitySlot slot)
                {
                    var ability = abilities[hero.Abilities.Single(binding => binding.Slot == slot.ToString()).AbilityId];
                    ability.Graph?.ValidateOverrideInputs(null);
                    return ability;
                }
                definitions.Add(hero.Id, new HeroDefinition(hero.Id, attributes, (FixedPoint)a.PathingRadius, Resolve(AbilitySlot.BasicAttack),
                    Resolve(AbilitySlot.Skill1), Resolve(AbilitySlot.Skill2), Resolve(AbilitySlot.Skill3), rules, overrides));
            }
            Definitions = definitions;
        }

        // 编辑器保存与双端加载走同一套槽位和来源输入校验。
        public static Dictionary<int, Ability> CompileAbilities(IReadOnlyDictionary<int, AbilityConfig> configs,
            IReadOnlyDictionary<int, BuffConfig> buffs, IReadOnlyDictionary<int, BuffGraphDefinition> definitions,
            out Dictionary<(AbilitySlot Slot, int AbilityId), Ability> overrides)
        {
            var abilities = configs.Values.ToDictionary(config => config.Id, config => config.CreateAbility(definitions));
            overrides = new Dictionary<(AbilitySlot, int), Ability>();
            foreach (var buff in buffs.Values)
            {
                if (buff.Graph == null)
                {
                    continue;
                }
                foreach (var node in buff.Graph.Nodes)
                {
                    if (node.Type != nameof(AbilityNodeKind.AddAbilityOverride))
                    {
                        continue;
                    }
                    if (!abilities.TryGetValue(node.AbilityId, out var ability) || ability.Graph == null ||
                        !Enum.TryParse<AbilitySlot>(node.Slot, out var slot) || !Enum.IsDefined(typeof(AbilitySlot), slot) ||
                        (ability.Type == AbilityType.BasicAttack) != (slot == AbilitySlot.BasicAttack))
                    {
                        throw new InvalidDataException($"Buff {buff.Id} 节点 {node.Id} 需要适用于 {node.Slot} 的技能，当前为 {node.AbilityId}。");
                    }
                    ability.Graph.ValidateOverrideInputs(definitions[buff.Id]);
                    overrides[(slot, ability.Id)] = ability;
                }
            }
            return abilities;
        }
    }
}
