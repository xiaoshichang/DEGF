using System;
using FixedNumerics;

namespace Moba.Battle
{
    // 编译时按声明类型校验读写，运行时按声明顺序直接索引。
    internal struct AbilityLocalValue
    {
        internal FixedPoint Number;
        internal FixedVector2 Vector;
        internal BattleEntityId Target;
    }

    /// <summary>一次施法独占的局部变量。动作和已发射的弹道共用此上下文，下一次施法另建实例。</summary>
    public sealed class AbilityContext
    {
        public BattleHero Caster { get; }
        public AbilitySpec Spec { get; }
        public BattleTarget Target { get; }
        internal readonly AbilityLocalValue[] Locals;
        internal BattleEffectContext Origin { get; set; }
        internal BattleEntityId Hit { get; set; }

        internal AbilityContext(BattleHero caster, AbilitySpec spec, BattleTarget target)
        {
            Caster = caster;
            Spec = spec;
            Target = target;
            Locals = new AbilityLocalValue[spec.Ability.Graph.Variables.Length];
        }

        internal bool Resolve(int index, out BattleHero hero)
        {
            Caster.Battle.GetSystem<BattleEntitySystem>().TryGetEntity(Locals[index].Target, out var entity);
            hero = entity as BattleHero;
            return hero != null;
        }

        internal BattleEntityId Find(AbilityTargetSource source)
        {
            switch (source)
            {
                case AbilityTargetSource.Caster: return Caster.Id;
                case AbilityTargetSource.Target1: return Target.EntityId;
                case AbilityTargetSource.Target2: return Target.SecondEntityId;
                case AbilityTargetSource.Hit: return Hit;
                default:
                    var relation = source == AbilityTargetSource.NearestEnemy ? BattleTargetRelation.Enemy : BattleTargetRelation.Ally;
                    var query = new BattleTargetQuery(Caster.Id, Caster.Transform.Position, Spec.CastRange, relation);
                    Caster.Battle.GetSystem<BattleTargetingSystem>().TryFindTarget(query, out var id);
                    return id;
            }
        }

        internal static FixedPoint Read(BattleEntityAttributeComponent a, BattleAttributeId id) => id switch
        {
            BattleAttributeId.Health => a.Health.CurrentValue,
            BattleAttributeId.MaxHealth => a.MaxHealth.CurrentValue,
            BattleAttributeId.Mana => a.Mana.CurrentValue,
            BattleAttributeId.MaxMana => a.MaxMana.CurrentValue,
            BattleAttributeId.AttackDamage => a.AttackDamage.CurrentValue,
            BattleAttributeId.AbilityPower => a.AbilityPower.CurrentValue,
            BattleAttributeId.Armor => a.Armor.CurrentValue,
            BattleAttributeId.MagicResist => a.MagicResist.CurrentValue,
            BattleAttributeId.MoveSpeed => a.MoveSpeed.CurrentValue,
            BattleAttributeId.AttackRange => a.AttackRange.CurrentValue,
            BattleAttributeId.AttackIntervalSeconds => a.AttackIntervalSeconds.CurrentValue,
            BattleAttributeId.AttackWindupSeconds => a.AttackWindupSeconds.CurrentValue,
            BattleAttributeId.CollisionRadius => a.CollisionRadius.CurrentValue,
            BattleAttributeId.AttackSpeedBonus => a.AttackSpeedBonus.CurrentValue,
            BattleAttributeId.Tenacity => a.Tenacity.CurrentValue,
            BattleAttributeId.HealingReceivedMultiplier => a.HealingReceivedMultiplier.CurrentValue,
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };
    }
}
