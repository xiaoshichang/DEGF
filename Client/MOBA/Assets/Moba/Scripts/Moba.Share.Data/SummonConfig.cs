using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using DE.Share.DataFramework;
using FixedNumerics;
using Moba.Battle;

namespace Moba.Share.Data
{
    [Serializable, DataContract]
    public sealed class SpawnAttributeConfig
    {
        [DataMember(Name = "attribute", Order = 0, IsRequired = true)] public string Attribute;
        [DataMember(Name = "expression", Order = 1, IsRequired = true)] public string Expression;
    }

    [Serializable, DataContract]
    public sealed class BehaviorConfig
    {
        [DataMember(Name = "type", Order = 0, IsRequired = true)] public string Type;
        [DataMember(Name = "children", Order = 1, EmitDefaultValue = false)] public BehaviorConfig[] Children;

        internal BehaviorDefinition Compile(bool hasAttack)
        {
            var children = Children ?? Array.Empty<BehaviorConfig>();
            if (Type == nameof(BehaviorKind.AutoAttack) && children.Length == 0 && hasAttack)
            {
                return new BehaviorDefinition(BehaviorKind.AutoAttack);
            }
            if (Type == nameof(BehaviorKind.Priority) && children.Length > 0 && !Array.Exists(children, c => c == null))
            {
                return new BehaviorDefinition(BehaviorKind.Priority, Array.ConvertAll(children, c => c.Compile(hasAttack)));
            }
            throw new InvalidDataException($"无效行为 {Type}。自动攻击需要普攻槽，优先级组合需要子行为。");
        }
    }

    [Serializable, DataContract]
    [JsonConfig("Summon", Key = nameof(Id))]
    public sealed partial class SummonConfig
    {
        [DataMember(Name = "id", Order = 0, IsRequired = true)] public int Id;
        [DataMember(Name = "name", Order = 1, IsRequired = true)] public string Name;
        [DataMember(Name = "movementMode", Order = 2, IsRequired = true)] public string MovementMode;
        [DataMember(Name = "attributes", Order = 3, IsRequired = true)] public UnitAttributeConfig Attributes;
        [DataMember(Name = "abilities", Order = 4, IsRequired = true)] public UnitAbilityBindingConfig[] Abilities;
        [DataMember(Name = "behavior", Order = 5, EmitDefaultValue = false)] public BehaviorConfig Behavior;
        [DataMember(Name = "presentation", Order = 6, IsRequired = true)] public UnitPresentationConfig Presentation;

        internal SummonDefinition Compile(Dictionary<int, Ability> abilities, BattleConflictRules rules,
            Dictionary<(AbilitySlot, int), Ability> overrides)
        {
            var a = Attributes;
            var mode = BattleRulesConfig.Parse<BattleUnitMovementMode>(MovementMode, "movementMode");
            if (Id <= 0 || string.IsNullOrWhiteSpace(Name) || Presentation?.PrefabPath == null ||
                !Presentation.PrefabPath.StartsWith("Moba/Asb/", StringComparison.Ordinal) || Presentation.PrefabPath.Contains("..") ||
                !AbilityConfig.ValidNumber(Presentation.ModelScale) || Presentation.ModelScale < 0 ||
                a == null || Abilities == null || a.MaxHealth <= 0 || a.MaxMana < 0 || a.AttackDamage < 0 || a.AbilityPower < 0 ||
                a.Armor < 0 || a.MagicResist < 0 || !AbilityConfig.ValidNumber(a.MoveSpeed) ||
                (mode == BattleUnitMovementMode.Stationary ? a.MoveSpeed != 0 : a.MoveSpeed <= 0) ||
                !AbilityConfig.ValidNumber(a.PathingRadius) || a.PathingRadius <= 0 || a.PathingRadius >= 1 ||
                !AbilityConfig.ValidNumber(a.CollisionRadius) || a.CollisionRadius <= 0 ||
                !AbilityConfig.ValidNumber(a.AttackRange) || a.AttackRange < 0 ||
                !(a.AttackIntervalSeconds > 0 && a.AttackWindupSeconds >= 0 && a.AttackWindupSeconds <= a.AttackIntervalSeconds))
            {
                throw new InvalidDataException($"召唤物 {Id} 的基础属性、移动模式或资源路径无效。");
            }
            var slots = new Ability[(int)AbilitySlot.Skill3 + 1];
            foreach (var binding in Abilities)
            {
                var slot = BattleRulesConfig.Parse<AbilitySlot>(binding?.Slot, "slot");
                if (slots[(int)slot] != null || !abilities.TryGetValue(binding.AbilityId, out var ability) ||
                    (slot == AbilitySlot.BasicAttack) != (ability.Type == AbilityType.BasicAttack) ||
                    ability.ManaCost > a.MaxMana || ability.Graph == null || slot == AbilitySlot.BasicAttack && a.AttackRange <= 0)
                {
                    throw new InvalidDataException($"召唤物 {Id} 的 {slot} 绑定无效。");
                }
                ability.Graph.ValidateOverrideInputs(null);
                slots[(int)slot] = ability;
            }
            var values = a.Compile();
            return new SummonDefinition(Id, values, (FixedPoint)a.PathingRadius, slots[0], slots[1], slots[2], slots[3],
                rules, overrides, mode, Behavior?.Compile(slots[0] != null));
        }
    }
}
