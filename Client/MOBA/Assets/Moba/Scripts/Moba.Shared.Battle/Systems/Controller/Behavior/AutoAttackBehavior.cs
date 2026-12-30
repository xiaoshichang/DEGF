namespace Moba.Battle
{
    /// <summary>仅在普攻射程内主动选敌。持续攻击、出手间隔与已锁定目标的追击由单位处理。</summary>
    public sealed class AutoAttackBehavior : IAIBehavior
    {
        public AIDecision Decide(in AIContext context)
        {
            const AbilitySlot slot = AbilitySlot.BasicAttack;
            if (!context.TryGetRange(slot, out var range))
            {
                return AIDecision.Pass;
            }
            if (context.IsActing || context.HasMoveIntent)
            {
                return AIDecision.Keep;
            }
            if (context.Intent is BattleAbilityIntent intent && (intent.Slot != slot || context.IsValidTarget(slot, intent.Target)))
            {
                return AIDecision.Keep;
            }
            if (context.IsBlockedByControl(slot) || !context.TryFindEnemy(range, out var id))
            {
                return AIDecision.Pass;
            }
            return AIDecision.FromCommand(context.CastAbility(slot, BattleTarget.FromEntity(id)));
        }
    }
}
