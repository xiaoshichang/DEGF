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

        internal static BattleCommandResult Evaluate(BattleHero hero, in BattleCommand command, out BattleIntentConflict conflict,
            out BattleOperation operation)
        {
            var current = hero.Intent.AbilityIntent;
            var rules = hero.Definition.ConflictRules;
            var pendingRow = current.HasValue ? rules[hero.Abilities[current.Value.Slot].Ability].Intent : rules.EmptyIntent;
            conflict = BattleIntentConflict.Keep;
            operation = BattleOperation.Move;
            if (command.Type == BattleCommandType.MoveDirection)
            {
                return command.Movement.IsZero ? BattleCommandResult.Accepted
                    : Resolve(operation, pendingRow, null, false, out conflict, out _);
            }

            var ability = hero.Abilities[command.Slot].Ability;
            operation = rules.Operation(ability);
            switch (command.Type)
            {
                case BattleCommandType.CastAbility:
                    if (ability.InputTrigger != AbilityInputTrigger.Instant)
                        return BattleCommandResult.InvalidCommand;
                    if (!MatchesTarget(ability, command.Target.Kind))
                        return BattleCommandResult.InvalidTarget;
                    break;

                case BattleCommandType.BeginAbility:
                    if (ability.InputTrigger == AbilityInputTrigger.Instant)
                        return BattleCommandResult.InvalidCommand;
                    if (ability.InputTrigger == AbilityInputTrigger.Charge
                        ? command.Target.Kind != BattleTargetKind.None : !MatchesTarget(ability, command.Target.Kind))
                        return BattleCommandResult.InvalidTarget;
                    break;

                case BattleCommandType.ReleaseAbility:
                case BattleCommandType.CancelAbility:
                    if (current is not BattleAbilityIntent pending || pending.Type != BattleCommandType.BeginAbility
                        || pending.Slot != command.Slot || pending.CommandSeq != command.BeginCommandSeq)
                        return BattleCommandResult.StaleOperation;

                    if (command.Type == BattleCommandType.CancelAbility || ability.InputTrigger == AbilityInputTrigger.Hold)
                    {
                        if (command.Target.Kind != BattleTargetKind.None) return BattleCommandResult.InvalidTarget;
                        conflict = BattleIntentConflict.Clear;
                        return BattleCommandResult.Accepted;
                    }
                    if (!MatchesTarget(ability, command.Target.Kind)) return BattleCommandResult.InvalidTarget;
                    conflict = BattleIntentConflict.Replace;
                    return BattleCommandResult.Accepted;

                default:
                    return BattleCommandResult.InvalidCommand;
            }

            bool sameTarget = operation == BattleOperation.BasicAttack && current is BattleAbilityIntent attack
                && attack.Slot == command.Slot && attack.Target.EntityId == command.Target.EntityId;
            return Resolve(operation, pendingRow, null, false, out conflict, out _, sameTarget);
        }

        private static bool MatchesTarget(Ability ability, BattleTargetKind kind) => ability.TargetType switch
        {
            AbilityTargetType.Self => kind == BattleTargetKind.None,
            AbilityTargetType.Direction => kind == BattleTargetKind.Direction,
            AbilityTargetType.Point => kind == BattleTargetKind.Point,
            AbilityTargetType.Enemy => kind == BattleTargetKind.Entity
                || (ability.Type == AbilityType.BasicAttack && kind == BattleTargetKind.None),
            AbilityTargetType.Ally => kind == BattleTargetKind.Entity,
            AbilityTargetType.EnemyPair => kind == BattleTargetKind.EntityPair,
            _ => false
        };
    }
}
