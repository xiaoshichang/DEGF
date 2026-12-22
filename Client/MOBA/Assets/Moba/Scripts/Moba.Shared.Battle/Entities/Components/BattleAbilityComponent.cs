using System;

namespace Moba.Battle
{
    /// <summary>授予某个实体的技能槽。重复选角时仅共享 Ability，每个实体独立持有自己的 Spec。</summary>
    public sealed class AbilitySpec
    {
        public BattleEntityId OwnerId { get; }
        public AbilitySlot Slot { get; }
        public Ability Ability { get; }
        public int AbilityId => Ability.Id;

        internal AbilitySpec(BattleEntityId ownerId, AbilitySlot slot, Ability ability)
        {
            OwnerId = ownerId;
            Slot = slot;
            Ability = ability;
        }
    }

    public sealed class BattleAbilityComponent : BattleComponent
    {
        private readonly AbilitySpec _skill1;
        private readonly AbilitySpec _skill2;
        private readonly AbilitySpec _skill3;

        internal BattleAbilityComponent(BattleEntityId ownerId, HeroDefinition definition)
        {
            _skill1 = new AbilitySpec(ownerId, AbilitySlot.Skill1, definition.Skill1);
            _skill2 = new AbilitySpec(ownerId, AbilitySlot.Skill2, definition.Skill2);
            _skill3 = new AbilitySpec(ownerId, AbilitySlot.Skill3, definition.Skill3);
        }

        public AbilitySpec this[AbilitySlot slot] => slot switch
        {
            AbilitySlot.Skill1 => _skill1,
            AbilitySlot.Skill2 => _skill2,
            AbilitySlot.Skill3 => _skill3,
            _ => throw new ArgumentOutOfRangeException(nameof(slot))
        };
    }
}
