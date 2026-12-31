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
        public IReadOnlyDictionary<int, SummonConfig> Summons { get; }
        public IReadOnlyDictionary<int, HeroConfig> Heroes { get; }
        public IReadOnlyDictionary<int, AbilityConfig> Abilities { get; }
        public IReadOnlyDictionary<int, ProjectileConfig> Projectiles { get; }
        public IReadOnlyDictionary<int, AreaConfig> Areas { get; }
        public SkillObjectDefinitions Objects { get; }
        public IReadOnlyDictionary<int, BuffConfig> Buffs { get; }
        public IReadOnlyDictionary<int, BuffGraphDefinition> BuffDefinitions { get; }
        public IReadOnlyDictionary<BattleTag, StatusRuleConfig> StatusRules { get; }
        public IReadOnlyDictionary<int, HeroDefinition> Definitions { get; }

        public BattleConfig() : this(null)
        {
        }

        public BattleConfig(string dataRoot, SummonConfig summonDraft = null, AbilityConfig abilityDraft = null,
            ProjectileConfig projectileDraft = null, AreaConfig areaDraft = null)
        {
            var projectiles = ProjectileConfigLoader.LoadAll(dataRoot);
            var areas = AreaConfigLoader.LoadAll(dataRoot);
            if (projectileDraft != null) projectiles[projectileDraft.Id] = projectileDraft;
            if (areaDraft != null) areas[areaDraft.Id] = areaDraft;
            Projectiles = projectiles;
            Areas = areas;
            Objects = new SkillObjectDefinitions(projectiles.Values, areas.Values);
            Buffs = BuffConfigLoader.LoadAll(dataRoot);
            BuffDefinitions = BuffConfig.CompileAll(Buffs);
            var skills = AbilityConfigLoader.LoadAll(dataRoot);
            if (abilityDraft != null) skills[abilityDraft.Id] = abilityDraft;
            Abilities = skills;
            var config = BattleRulesConfigLoader.Load(dataRoot);
            var rules = config.Compile(Abilities.Values);
            StatusRules = config.StatusRules.ToDictionary(row => BattleTagRegistry.Get(row.Tag));
            Heroes = HeroConfigLoader.LoadAll(dataRoot);
            var definitions = new SortedList<int, HeroDefinition>();
            var abilities = CompileAbilities(Abilities, Buffs, BuffDefinitions, Objects, out var overrides);
            var templates = SummonConfigLoader.LoadAll(dataRoot);
            if (summonDraft != null) templates[summonDraft.Id] = summonDraft;
            Summons = templates;
            var summons = new SortedList<int, SummonDefinition>();
            foreach (var item in Summons.Values)
            {
                summons.Add(item.Id, item.Compile(abilities, rules, overrides));
                foreach (var binding in item.Abilities)
                {
                    if (Abilities[binding.AbilityId].Graph.Nodes.Any(n => n.Type == nameof(AbilityNodeKind.SpawnUnit)))
                    {
                        throw new InvalidDataException($"召唤物 {item.Id} 不能再次召唤单位。");
                    }
                }
            }
            foreach (var item in Abilities.Values)
            {
                foreach (var node in item.Graph?.Nodes ?? Array.Empty<AbilityNodeConfig>())
                {
                    if (node.Type == nameof(AbilityNodeKind.SpawnUnit) && !summons.ContainsKey(node.SummonId))
                    {
                        throw new InvalidDataException($"技能 {item.Id} 节点 {node.Id} 引用的召唤物 {node.SummonId} 不存在。");
                    }
                }
            }
            foreach (var hero in Heroes.Values)
            {
                string error = hero.ValidateAbilityReferences(Abilities);
                if (error != null)
                {
                    throw new InvalidDataException(error);
                }

                var a = hero.Attributes;
                var attributes = a.Compile();
                Ability Resolve(AbilitySlot slot)
                {
                    var ability = abilities[hero.Abilities.Single(binding => binding.Slot == slot.ToString()).AbilityId];
                    ability.Graph?.ValidateOverrideInputs(null);
                    return ability;
                }
                definitions.Add(hero.Id, new HeroDefinition(hero.Id, attributes, (FixedPoint)a.PathingRadius, Resolve(AbilitySlot.BasicAttack),
                    Resolve(AbilitySlot.Skill1), Resolve(AbilitySlot.Skill2), Resolve(AbilitySlot.Skill3), rules, overrides, summons));
            }
            Definitions = definitions;
        }

        // 编辑器保存与双端加载走同一套槽位和来源输入校验。
        public static Dictionary<int, Ability> CompileAbilities(IReadOnlyDictionary<int, AbilityConfig> configs,
            IReadOnlyDictionary<int, BuffConfig> buffs, IReadOnlyDictionary<int, BuffGraphDefinition> definitions, SkillObjectDefinitions objects,
            out Dictionary<(AbilitySlot Slot, int AbilityId), Ability> overrides)
        {
            var abilities = configs.Values.ToDictionary(config => config.Id, config => config.CreateAbility(definitions, objects));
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
