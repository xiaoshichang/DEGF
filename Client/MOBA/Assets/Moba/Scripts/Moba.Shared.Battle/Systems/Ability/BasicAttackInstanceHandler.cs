using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>两类普攻共用起手和出手复核。出手后伤害请求独立于当前动作和待执行意图。</summary>
    internal sealed class BasicAttackInstanceHandler
    {
        private static readonly BattleTagContainer AttackTags = new(BattleTags.Damage_Source_BasicAttack);
        private readonly BattleTargetingSystem _targeting;

        internal BasicAttackInstanceHandler(BattleTargetingSystem targeting) => _targeting = targeting;

        internal AbilityInstance? TryStart(BattleHero hero, in BattleAbilityIntent request, FixedPoint now)
        {
            var spec = hero.Abilities[request.Slot];
            if (!spec.CanStart(now) || hero.Abilities.Restriction(BattleOperation.BasicAttack).HasValue ||
                _targeting.ValidateTarget(hero, spec, request.Target).Status != BattleTargetStatus.Ready)
                return null;

            // 允许下一击衔接未结束的后摇，但等待间隔或追击不能提前截断后摇。
            var action = hero.Action;
            if (action.Instance.HasValue) action.End();
            FaceTarget(hero, request.Target);
            action.Begin(spec, request, now);
            return spec.CastPointSeconds == 0 ? Release(hero, action.Instance.Value, now) : null;
        }

        internal AbilityInstance? AdvanceWindup(BattleHero hero, in AbilityInstance instance, FixedPoint now)
        {
            var phase = hero.Action.Current;
            var target = _targeting.ValidateTarget(hero, instance.Spec, instance.Target);
            if (target.Status == BattleTargetStatus.Invalid)
            {
                hero.Action.End();
                return null;
            }
            FaceTarget(hero, instance.Target);
            if (now < phase.PhaseStartTime + phase.PhaseDuration || now < instance.Spec.NextAttackTime) return null;

            // 短暂出圈不重置前摇。到期仍超距则取消本击，交还尚有效的请求给追击系统。
            // 状态禁止新操作与打断在途动作分别配置。命中打断规则时，状态生效处已结束动作。
            if (target.Status != BattleTargetStatus.Ready)
            {
                hero.Action.End();
                return null;
            }
            return Release(hero, instance, now);
        }

        internal static void FaceTarget(BattleHero hero, BattleTarget target)
        {
            var enemy = (BattleHero)hero.Battle.GetSystem<BattleEntitySystem>().GetEntity(target.EntityId);
            if (FixedVector2.TryNormalize(enemy.Transform.Position - hero.Transform.Position, out var direction))
                hero.Transform.Direction = direction;
        }

        private static AbilityInstance Release(BattleHero hero, in AbilityInstance instance, FixedPoint now)
        {
            hero.Battle.Events.Add(new BattleEvent(BattleEventType.BasicAttackReleased, instance.Target.EntityId,
                0, hero.Id, instance.ActionSequence));
            instance.Spec.CommitRelease(now);
            if (hero.Intent.AbilityIntent is BattleAbilityIntent pending && pending.CommandSeq == instance.CommandSeq
                && pending.ConsumeOnRelease)
                hero.Intent.AbilityIntent = null;

            // 失明或攻击力为零也消耗本击和攻击间隔。结算队列只接收正伤害。
            var multiplier = hero.Battle.GetSystem<BattleBuffSystem>().ConsumeAttack(hero);
            var damage = FixedMath.Min(int.MaxValue, hero.Attributes.AttackDamage.CurrentValue * multiplier);
            if (damage > 0 && !hero.Abilities.IsStatusActive(BattleStatusKind.Blind))
            {
                var source = new BattleEffectContext(hero.Id, now, abilityId: instance.Spec.AbilityId,
                    actionSequence: instance.ActionSequence);
                var hit = new BattleDamageRequest(source, instance.Target.EntityId, BattleDamageType.Physical,
                    damage, tags: AttackTags);
                if (instance.Spec.Ability.AttackType == BasicAttackType.Melee)
                    hero.Battle.GetSystem<BattleSettlementSystem>().Enqueue(hit);
                else
                    hero.Battle.GetSystem<BattleProjectileSystem>().Launch(hero.Transform.Position, instance.Spec.ProjectileSpeed, hit, multiplier > 1);
            }

            var duration = instance.Spec.RecoverySeconds;
            if (duration == 0)
                hero.Action.End();
            else
                hero.Action.ChangePhase(AbilityPhase.Recovery, now, duration);
            return instance;
        }
    }
}
