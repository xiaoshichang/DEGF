namespace Moba.Battle
{
    /// <summary>只读仲裁。当前只接入意图，动作阶段和状态限制由规则编辑器传入预览。</summary>
    public static class BattleCommandArbiter
    {
        public static BattleCommandResult Resolve(BattleOperation operation, BattleRuleRow<BattleIntentConflict> pending,
            BattleActionRule? active, bool blocked, out BattleIntentConflict intent, out BattleActionConflict action,
            bool sameBasicAttackTarget = false)
        {
            intent = pending[operation];
            action = active?.Incoming[operation] ?? BattleActionConflict.Allow;
            if (!blocked && intent != BattleIntentConflict.Reject && action != BattleActionConflict.Reject)
            {
                // 重复普攻不重置起手序号，也不能绕过拒绝规则。
                if (operation == BattleOperation.BasicAttack && sameBasicAttackTarget)
                {
                    intent = BattleIntentConflict.Keep;
                    action = BattleActionConflict.Allow;
                }
                return BattleCommandResult.Accepted;
            }

            // 任一层拒绝时，绝不提交另一层的清除、替换或打断。
            intent = BattleIntentConflict.Keep;
            action = BattleActionConflict.Allow;
            return BattleCommandResult.ConflictRejected;
        }

        internal static BattleCommandResult Evaluate(BattleHero hero, BattleOperation operation, in BattleTarget target,
            out BattleIntentConflict conflict)
        {
            var current = hero.Intent.AbilityIntent;
            var rules = hero.Definition.ConflictRules;
            var row = current.HasValue ? rules[hero.Abilities[current.Value.Slot].Ability].Intent : rules.EmptyIntent;
            bool sameTarget = operation == BattleOperation.BasicAttack && current is BattleAbilityIntent attack
                && attack.Slot == AbilitySlot.BasicAttack && attack.Target.EntityId == target.EntityId;
            return Resolve(operation, row, null, false, out conflict, out _, sameTarget);
        }
    }
}
