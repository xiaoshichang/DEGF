using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>推进前摇、出手和后摇。当前仅开放普攻槽，主动技能仍停留在意图层。</summary>
    internal sealed class AbilityInstanceHandler
    {
        private readonly BattleTargetingSystem _targeting;

        internal AbilityInstanceHandler(BattleTargetingSystem targeting) => _targeting = targeting;

        internal AbilityInstance? Advance(BattleHero hero, FixedPoint now)
        {
            var action = hero.Action;
            if (action.Instance is AbilityInstance active)
            {
                var phase = action.Current;
                if (phase.Phase == AbilityPhase.Windup)
                    return AdvanceWindup(hero, active, now);

                if (now >= phase.PhaseStartTime + phase.PhaseDuration)
                    action.End();
                else if (BattleCommandArbiter.CurrentRule(hero)?.Incoming[BattleOperation.BasicAttack] == BattleActionConflict.Reject)
                    return null;
            }
            else if (action.Current.ActionSequence != 0) return null; // 调试探针拥有的阶段。

            if (hero.Intent.AbilityIntent is not BattleAbilityIntent request || request.Slot != AbilitySlot.BasicAttack)
                return null;

            var spec = hero.Abilities[request.Slot];
            if (!spec.CanStart(now) || hero.Abilities.Restriction(BattleOperation.BasicAttack).HasValue ||
                _targeting.ValidateTarget(hero, spec, request.Target).Status != BattleTargetStatus.Ready)
                return null;

            // 允许下一击衔接未结束的后摇，但等待间隔或追击不能提前截断后摇。
            if (action.Instance.HasValue) action.End();
            action.Begin(spec, request, now);
            return spec.CastPointSeconds == 0 ? Release(hero, action.Instance.Value, now) : null;
        }

        private AbilityInstance? AdvanceWindup(BattleHero hero, in AbilityInstance instance, FixedPoint now)
        {
            var phase = hero.Action.Current;
            var target = _targeting.ValidateTarget(hero, instance.Spec, instance.Target);
            if (target.Status == BattleTargetStatus.Invalid)
            {
                hero.Action.End();
                return null;
            }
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

        private static AbilityInstance Release(BattleHero hero, in AbilityInstance instance, FixedPoint now)
        {
            instance.Spec.CommitRelease(now);
            if (hero.Intent.AbilityIntent is BattleAbilityIntent pending && pending.CommandSeq == instance.CommandSeq
                && pending.ConsumeOnRelease)
                hero.Intent.AbilityIntent = null;

            var duration = instance.Spec.RecoverySeconds;
            if (duration == 0)
                hero.Action.End();
            else
                hero.Action.ChangePhase(AbilityPhase.Recovery, now, duration);
            return instance;
        }
    }
}
