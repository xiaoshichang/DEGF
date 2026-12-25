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
        public IReadOnlyDictionary<int, HeroDefinition> Definitions { get; }

        public BattleConfig() : this(null)
        {
        }

        public BattleConfig(string dataRoot)
        {
            Abilities = AbilityConfigLoader.LoadAll(dataRoot);
            var rules = BattleRulesConfigLoader.Load(dataRoot).Compile(Abilities.Values);
            Heroes = HeroConfigLoader.LoadAll(dataRoot);
            var definitions = new SortedList<int, HeroDefinition>();
            var abilities = Abilities.Values.ToDictionary(config => config.Id, config => config.CreateAbility());
            foreach (var hero in Heroes.Values)
            {
                string error = hero.ValidateAbilityReferences(Abilities);
                if (error != null)
                    throw new InvalidDataException(error);

                var a = hero.Attributes;
                var attributes = BattleEntityAttributeValues.FromConfig(a.MaxHealth, a.MaxMana, a.AttackDamage, a.AbilityPower, a.Armor, a.MagicResist,
                    a.MoveSpeed, a.AttackRange, a.AttackIntervalSeconds, a.AttackWindupSeconds, a.CollisionRadius);
                Ability Resolve(AbilitySlot slot) => abilities[hero.Abilities.Single(binding => binding.Slot == slot.ToString()).AbilityId];
                definitions.Add(hero.Id, new HeroDefinition(hero.Id, attributes, (FixedPoint)a.PathingRadius, Enum.Parse<BasicAttackType>(hero.BasicAttack.Type),
                    (FixedPoint)hero.BasicAttack.RecoverySeconds, (FixedPoint)hero.BasicAttack.ProjectileSpeed,
                    Resolve(AbilitySlot.Skill1), Resolve(AbilitySlot.Skill2), Resolve(AbilitySlot.Skill3), rules));
            }
            Definitions = definitions;
        }
    }
}
