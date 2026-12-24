using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>授予一个单位的能力槽。普攻直接读取当前属性，攻速变化后无需刷新定义或重建槽位。</summary>
    public sealed class AbilitySpec
    {
        private readonly BattleHero _owner;

        public BattleEntityId OwnerId => _owner.Id;
        public AbilitySlot Slot { get; }
        public Ability Ability { get; }
        public int AbilityId => Ability.Id;

        public FixedPoint CastRange => Ability.Type == AbilityType.BasicAttack
            ? _owner.Attributes.AttackRange.CurrentValue : Ability.CastRange;
        public FixedPoint CastPointSeconds => Ability.Type == AbilityType.BasicAttack
            ? _owner.Attributes.AttackWindupSeconds.CurrentValue : Ability.CastPointSeconds;

        /// <summary>仅普攻有出手到出手的间隔。普通技能使用自己的冷却。</summary>
        public FixedPoint? AttackIntervalSeconds => Ability.Type == AbilityType.BasicAttack
            ? _owner.Attributes.AttackIntervalSeconds.CurrentValue : null;

        internal AbilitySpec(BattleHero owner, AbilitySlot slot, Ability ability)
        {
            _owner = owner;
            Slot = slot;
            Ability = ability;
        }
    }

    public sealed class BattleHeroAbilityComponent : BattleEntityComponent
    {
        private readonly AbilitySpec _basicAttack;
        private readonly AbilitySpec _skill1;
        private readonly AbilitySpec _skill2;
        private readonly AbilitySpec _skill3;

        internal BattleHeroAbilityComponent(BattleHero owner)
        {
            var definition = owner.Definition;
            _basicAttack = new AbilitySpec(owner, AbilitySlot.BasicAttack, definition.BasicAttack);
            _skill1 = new AbilitySpec(owner, AbilitySlot.Skill1, definition.Skill1);
            _skill2 = new AbilitySpec(owner, AbilitySlot.Skill2, definition.Skill2);
            _skill3 = new AbilitySpec(owner, AbilitySlot.Skill3, definition.Skill3);
        }

        public AbilitySpec this[AbilitySlot slot] => slot switch
        {
            AbilitySlot.BasicAttack => _basicAttack,
            AbilitySlot.Skill1 => _skill1,
            AbilitySlot.Skill2 => _skill2,
            AbilitySlot.Skill3 => _skill3,
            _ => throw new ArgumentOutOfRangeException(nameof(slot))
        };
    }
}
