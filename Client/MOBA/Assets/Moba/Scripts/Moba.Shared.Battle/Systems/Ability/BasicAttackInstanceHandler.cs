using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>普攻的转向、攻击间隔和出手采样。伤害、弹道和表现由绑定的技能图决定。</summary>
    internal static class BasicAttackInstanceHandler
    {
        internal static void FaceTarget(BattleUnit unit, BattleTarget target)
        {
            var enemy = (BattleUnit)unit.Battle.GetSystem<BattleEntitySystem>().GetEntity(target.EntityId);
            if (FixedVector2.TryNormalize(enemy.Transform.Position - unit.Transform.Position, out var direction))
            {
                unit.Transform.Direction = direction;
            }
        }

        internal static bool Commit(BattleUnit unit, in AbilityInstance instance, FixedPoint now)
        {
            unit.Battle.Events.Add(new BattleEvent(BattleEventType.BasicAttackReleased, instance.Target.EntityId,
                0, unit.Id, instance.ActionSequence, abilityId: instance.Spec.AbilityId));
            instance.Spec.CommitRelease(now);
            if (unit.Intent.AbilityIntent is BattleAbilityIntent pending && pending.CommandSeq == instance.CommandSeq
                && pending.ConsumeOnRelease)
            {
                unit.Intent.AbilityIntent = null;
            }

            // 失明或攻击力为零也消耗本击和攻击间隔。结算队列只接收正伤害。
            instance.Context.AttackDamage = unit.Attributes.AttackDamage.CurrentValue;
            return instance.Context.AttackDamage > 0 && !unit.Controls.IsStatusActive(BattleTags.State_Control_Blind);
        }
    }
}
