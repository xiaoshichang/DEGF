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
        public FixedPoint AttackRecoverySeconds { get; }
        public FixedPoint AttackProjectileSpeed { get; }
        public Ability Skill1 { get; }
        public Ability Skill2 { get; }
        public Ability Skill3 { get; }
        public BattleConflictRules ConflictRules { get; }

        public Ability this[AbilitySlot slot] => slot switch
        {
            AbilitySlot.BasicAttack => BasicAttack,
            AbilitySlot.Skill1 => Skill1,
            AbilitySlot.Skill2 => Skill2,
            AbilitySlot.Skill3 => Skill3,
            _ => throw new System.ArgumentOutOfRangeException(nameof(slot))
        };

        public HeroDefinition(int id, in BattleEntityAttributeValues attributes, FixedPoint pathingRadius, BasicAttackType basicAttack,
            FixedPoint attackRecoverySeconds, FixedPoint attackProjectileSpeed,
            Ability skill1, Ability skill2, Ability skill3, BattleConflictRules conflictRules)
        {
            Id = id;
            Attributes = attributes;
            PathingRadius = pathingRadius;
            BasicAttack = basicAttack switch
            {
                BasicAttackType.Melee => Ability.MeleeBasicAttack,
                BasicAttackType.Ranged => Ability.RangedBasicAttack,
                _ => throw new System.ArgumentOutOfRangeException(nameof(basicAttack))
            };
            AttackRecoverySeconds = attackRecoverySeconds;
            AttackProjectileSpeed = attackProjectileSpeed;
            Skill1 = skill1;
            Skill2 = skill2;
            Skill3 = skill3;
            ConflictRules = conflictRules;
        }
    }
}
