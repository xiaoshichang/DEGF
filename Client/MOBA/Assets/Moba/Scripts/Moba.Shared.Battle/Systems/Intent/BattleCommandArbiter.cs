namespace Moba.Battle
{
    /// <summary>只读仲裁。意图、当前动作和状态限制全部通过后，调用方才提交变更。</summary>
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

        internal static BattleActionRule? CurrentRule(BattleHero hero)
        {
            var action = hero.Action.Current;
            if (action.ActionSequence == 0)
            {
                return null;
            }
            var rules = hero.Definition.ConflictRules[hero.Definition.Resolve(action.Slot, action.AbilityId)];
            return rules.TryGetAction(action.Phase, out var row) ? row : null;
        }

        // 动作和状态都可能暂停移动。来源变化时重新合并，包括移动阶段之后发生的死亡打断。
        internal static void RefreshMovementBlock(BattleHero hero)
        {
            hero.Movement.IsBlocked = hero.Action.Current.Phase == AbilityPhase.Dashing ||
                CurrentRule(hero)?.ExistingMovement == BattleExistingMovement.Suspend ||
                hero.Controls.ActionRestriction(BattleOperation.Move).HasValue;
        }

        internal static BattleCommandResult Evaluate(BattleHero hero, BattleOperation operation, in BattleTarget target,
            BattleTagContainer tags, out BattleIntentConflict conflict, out BattleActionConflict action)
        {
            var current = hero.Intent.AbilityIntent;
            var rules = hero.Definition.ConflictRules;
            var row = current.HasValue ? rules[hero.Abilities[current.Value.Slot].Ability].Intent : rules.EmptyIntent;
            bool sameTarget = operation == BattleOperation.BasicAttack && current is BattleAbilityIntent attack
                && attack.Slot == AbilitySlot.BasicAttack && attack.Target.EntityId == target.EntityId;
            bool blocked = hero.Controls.Restriction(operation, tags).HasValue;
            return Resolve(operation, row, CurrentRule(hero), blocked, out conflict, out action, sameTarget);
        }
    }
}
