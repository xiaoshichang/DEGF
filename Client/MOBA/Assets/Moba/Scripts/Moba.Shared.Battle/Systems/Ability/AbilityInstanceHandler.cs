using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>推进前摇、出手和后摇。当前仅开放普攻槽，主动技能仍停留在意图层。</summary>
    internal sealed class AbilityInstanceHandler
    {
        private readonly BasicAttackInstanceHandler _basicAttack;

        internal AbilityInstanceHandler(BattleTargetingSystem targeting) => _basicAttack = new BasicAttackInstanceHandler(targeting);

        internal AbilityInstance? Advance(BattleHero hero, FixedPoint now)
        {
            var action = hero.Action;
            if (action.Instance is AbilityInstance active)
            {
                var phase = action.Current;
                if (phase.Phase == AbilityPhase.Windup)
                    return _basicAttack.AdvanceWindup(hero, active, now);

                if (now >= phase.PhaseStartTime + phase.PhaseDuration)
                    action.End();
                else if (BattleCommandArbiter.CurrentRule(hero)?.Incoming[BattleOperation.BasicAttack] == BattleActionConflict.Reject)
                    return null;
            }
            else if (action.Current.ActionSequence != 0) return null; // 调试探针拥有的阶段。

            return hero.Intent.AbilityIntent is BattleAbilityIntent request && request.Slot == AbilitySlot.BasicAttack
                ? _basicAttack.TryStart(hero, request, now) : null;
        }
    }
}
