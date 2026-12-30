using System.Collections.Generic;
using FixedNumerics;

namespace Moba.Battle
{
    public enum BattleUnitMovementMode { Ground, Stationary }

    /// <summary>单位共享的静态战斗定义。未装配的能力槽保持为空。</summary>
    public abstract class BattleUnitDefinition
    {
        public BattleUnitMovementMode MovementMode { get; }
        public int Id { get; }
        public BattleEntityAttributeValues Attributes { get; }
        public FixedPoint PathingRadius { get; }
        public Ability BasicAttack { get; }
        public Ability Skill1 { get; }
        public Ability Skill2 { get; }
        public Ability Skill3 { get; }
        public BattleConflictRules ConflictRules { get; }

        // 节点引用的技能不会占用新的操作槽。Buff 可来自其他单位，全体共享只读表。
        public IReadOnlyDictionary<(AbilitySlot Slot, int AbilityId), Ability> OverrideAbilities { get; }

        public Ability Resolve(AbilitySlot slot, int abilityId)
        {
            if (slot < AbilitySlot.BasicAttack || slot > AbilitySlot.Skill3)
            {
                return null;
            }
            var bound = this[slot];
            if (bound?.Id == abilityId)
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

        protected BattleUnitDefinition(int id, in BattleEntityAttributeValues attributes, FixedPoint pathingRadius, Ability basicAttack,
            Ability skill1, Ability skill2, Ability skill3, BattleConflictRules conflictRules,
            IReadOnlyDictionary<(AbilitySlot Slot, int AbilityId), Ability> overrideAbilities, BattleUnitMovementMode movementMode)
        {
            MovementMode = movementMode;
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
