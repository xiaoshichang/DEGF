using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>普攻的转向、攻击间隔和强化消费。伤害、弹道和表现由绑定的技能图决定。</summary>
    internal static class BasicAttackInstanceHandler
    {
        internal static void FaceTarget(BattleHero hero, BattleTarget target)
        {
            var enemy = (BattleHero)hero.Battle.GetSystem<BattleEntitySystem>().GetEntity(target.EntityId);
            if (FixedVector2.TryNormalize(enemy.Transform.Position - hero.Transform.Position, out var direction))
                hero.Transform.Direction = direction;
        }

        internal static bool Commit(BattleHero hero, in AbilityInstance instance, FixedPoint now)
        {
            hero.Battle.Events.Add(new BattleEvent(BattleEventType.BasicAttackReleased, instance.Target.EntityId,
                0, hero.Id, instance.ActionSequence));
            instance.Spec.CommitRelease(now);
            if (hero.Intent.AbilityIntent is BattleAbilityIntent pending && pending.CommandSeq == instance.CommandSeq
                && pending.ConsumeOnRelease)
                hero.Intent.AbilityIntent = null;

            // 失明或攻击力为零也消耗本击和攻击间隔。结算队列只接收正伤害。
            var multiplier = hero.Battle.GetSystem<BattleBuffSystem>().ConsumeAttack(hero);
            instance.Context.Empowered = multiplier > 1;
            instance.Context.AttackDamage = FixedMath.Min(int.MaxValue, hero.Attributes.AttackDamage.CurrentValue * multiplier);
            return instance.Context.AttackDamage > 0 && !hero.Abilities.IsStatusActive(BattleStatusKind.Blind);
        }
    }
}
