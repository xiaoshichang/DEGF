using System.Collections.Generic;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>同一英雄的多个席位共享四个能力定义，各自装配槽位和属性。</summary>
    public sealed class HeroDefinition
    {
        public int Id { get; }
        public BattleEntityAttributeValues Attributes { get; }
        public FixedPoint PathingRadius { get; }
        public Ability BasicAttack { get; }
        public Ability Skill1 { get; }
        public Ability Skill2 { get; }
        public Ability Skill3 { get; }
        public BattleConflictRules ConflictRules { get; }

        // 节点引用的技能不会占用新的操作槽。Buff 可来自其他英雄，全体共享只读表。
        public IReadOnlyDictionary<(AbilitySlot Slot, int AbilityId), Ability> OverrideAbilities { get; }

        public Ability Resolve(AbilitySlot slot, int abilityId)
        {
            if (slot < AbilitySlot.BasicAttack || slot > AbilitySlot.Skill3)
            {
                return null;
            }
            var bound = this[slot];
            if (bound.Id == abilityId)
            {
                return bound;
            }
            return OverrideAbilities.TryGetValue((slot, abilityId), out var ability) ? ability : null;
        }

        public Ability this[AbilitySlot slot] => slot switch
        {
            AbilitySlot.BasicAttack => BasicAttack,
            AbilitySlot.Skill1 => Skill1,
            AbilitySlot.Skill2 => Skill2,
            AbilitySlot.Skill3 => Skill3,
            _ => throw new System.ArgumentOutOfRangeException(nameof(slot))
        };

        public HeroDefinition(int id, in BattleEntityAttributeValues attributes, FixedPoint pathingRadius, Ability basicAttack,
            Ability skill1, Ability skill2, Ability skill3, BattleConflictRules conflictRules,
            IReadOnlyDictionary<(AbilitySlot Slot, int AbilityId), Ability> overrideAbilities)
        {
            Id = id;
            Attributes = attributes;
            PathingRadius = pathingRadius;
            BasicAttack = basicAttack;
            Skill1 = skill1;
            Skill2 = skill2;
            Skill3 = skill3;
            ConflictRules = conflictRules;
            OverrideAbilities = overrideAbilities;
        }
    }
}
