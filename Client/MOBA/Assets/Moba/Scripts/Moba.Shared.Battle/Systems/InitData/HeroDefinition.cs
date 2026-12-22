namespace Moba.Battle
{
    public enum BasicAttackType { Melee, Ranged }

    /// <summary>一份英雄定义可以被多个席位引用。基础属性按值读取，普攻独立于三个技能槽。</summary>
    public sealed class HeroDefinition
    {
        public int Id { get; }
        public BattleAttributeValues Attributes { get; }
        public BasicAttackType BasicAttack { get; }
        public Ability Skill1 { get; }
        public Ability Skill2 { get; }
        public Ability Skill3 { get; }

        public HeroDefinition(int id, in BattleAttributeValues attributes, BasicAttackType basicAttack,
            Ability skill1, Ability skill2, Ability skill3)
        {
            Id = id;
            Attributes = attributes;
            BasicAttack = basicAttack;
            Skill1 = skill1;
            Skill2 = skill2;
            Skill3 = skill3;
        }
    }
}
