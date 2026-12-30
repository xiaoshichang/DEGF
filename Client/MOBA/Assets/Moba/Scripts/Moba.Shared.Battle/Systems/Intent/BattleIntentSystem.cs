namespace Moba.Battle
{
    /// <summary>按队列顺序仲裁操作。移动控制系统在输入消费结束后读取最终意图。</summary>
    public sealed class BattleIntentSystem : BattleSystem
    {
        private BattleEntitySystem _entities;

        private BattleTargetingSystem _targeting;

        protected override void OnInit()
        {
            _entities = Battle.GetSystem<BattleEntitySystem>();
            _targeting = Battle.GetSystem<BattleTargetingSystem>();
        }

        /// <summary>独立请求按指令顺序交付，不占用待激活槽，也不跨帧排队。</summary>
        public event System.Action<BattleHero, BattleAbilityIntent> IndependentRequested;

        protected override void OnUnInit()
        {
            IndependentRequested = null;
            _entities = null;
            _targeting = null;
        }

        public BattleCommandResult ProcessInput(BattleEntityId executor, in BattleInput input) => ProcessInput(executor, input, out _);

        public BattleCommandResult ProcessInput(BattleEntityId executor, in BattleInput input, out BattleTargetResult? target)
        {
            target = null;
            var result = BattleCommandCodec.Decode(input, out var command);
            if (result == BattleCommandResult.Accepted)
            {
                result = Apply(executor, input.CommandSeq, command, out target);
            }
            Battle.Recorder?.Input(executor, input);
            return result;
        }

        /// <summary>本地逻辑可直接提交强类型指令，沿用同一套校验与冲突规则。</summary>
        public BattleCommandResult ProcessCommand(BattleEntityId executor, uint commandSeq, in BattleCommand command)
        {
            var result = command.Validate(commandSeq);
            return result == BattleCommandResult.Accepted ? Apply(executor, commandSeq, command, out _) : result;
        }

        private BattleCommandResult Apply(BattleEntityId executor, uint sequence, in BattleCommand command, out BattleTargetResult? target)
        {
            target = null;
            if (!_entities.TryGetEntity(executor, out var entity) || entity is not BattleHero hero || !hero.IsSimulated || !hero.Life.IsAlive)
            {
                return BattleCommandResult.InvalidExecutor;
            }
            if (command.Type == BattleCommandType.MoveDirection)
            {
                return ApplyMovement(hero, command.Movement);
            }
            if (hero.SimulationMode != BattleEntitySimulationMode.Authority)
            {
                return BattleCommandResult.InvalidExecutor;
            }

            var spec = hero.Abilities[command.Slot];
            if (command.Type is BattleCommandType.ReleaseAbility or BattleCommandType.CancelAbility)
            {
                return FinishAbilityInput(hero, spec, sequence, command, out target);
            }

            // 新指令必须匹配按下时的授予实例，已接受的连续普攻在每次起手时重新选取技能。
            if (command.OverrideBuffInstanceId != spec.OverrideBuffInstanceId)
            {
                return BattleCommandResult.StaleOperation;
            }
            var trigger = spec.Ability.InputTrigger;
            var expected = trigger == AbilityInputTrigger.Instant ? BattleCommandType.CastAbility : BattleCommandType.BeginAbility;
            if (command.Type != expected)
            {
                return BattleCommandResult.InvalidCommand;
            }

            if (trigger == AbilityInputTrigger.Charge)
            {
                if (command.Target.Kind != BattleTargetKind.None)
                {
                    return BattleCommandResult.InvalidTarget;
                }
            }
            else
            {
                target = _targeting.ResolveTarget(hero, spec, command.Target);
                if (target.Value.Status == BattleTargetStatus.Invalid)
                {
                    return BattleCommandResult.InvalidTarget;
                }
            }

            // 被拒绝的技能不得提前打断普攻或清掉原意图。
            if (spec.Slot != AbilitySlot.BasicAttack && spec.Ability.Graph != null && !spec.CanStart(Battle.Time))
            {
                return BattleCommandResult.InvalidAbility;
            }
            var operation = hero.Definition.ConflictRules.Operation(spec.Ability);
            var resolved = target?.Target ?? BattleTarget.None;
            if (spec.Ability.Graph?.HasDash == true &&
                !DashNode.TryEndpoint(hero, resolved.Vector, spec.CastRange, out _))
            {
                return BattleCommandResult.InvalidTarget;
            }
            var result = BattleCommandArbiter.Evaluate(hero, operation, resolved, spec.Ability.Tags, out var conflict, out var action);
            if (result != BattleCommandResult.Accepted)
            {
                return result;
            }

            if (action == BattleActionConflict.Interrupt)
            {
                hero.Action.End();
            }
            if (conflict == BattleIntentConflict.Clear)
            {
                hero.Intent.AbilityIntent = null;
            }
            else if (conflict == BattleIntentConflict.Replace)
            {
                hero.Movement.LastChaseFailure = BattleChaseFailure.None;
                bool single = operation == BattleOperation.BasicAttack && !hero.Intent.MoveIntent.IsZero;
                hero.Intent.AbilityIntent = new BattleAbilityIntent(sequence, command, resolved, single);
            }
            if (operation == BattleOperation.Independent)
            {
                if (spec.Ability.Graph?.ToggleBuffId > 0 && !spec.TryToggle(sequence, resolved))
                {
                    return BattleCommandResult.InvalidAbility;
                }
                IndependentRequested?.Invoke(hero, new BattleAbilityIntent(sequence, command, resolved));
            }
            return BattleCommandResult.Accepted;
        }

        private BattleCommandResult FinishAbilityInput(BattleHero hero, AbilitySpec spec, uint sequence, in BattleCommand command,
            out BattleTargetResult? target)
        {
            target = null;
            if (hero.Intent.AbilityIntent is not BattleAbilityIntent pending || pending.Type != BattleCommandType.BeginAbility
                || pending.Slot != command.Slot || pending.CommandSeq != command.BeginCommandSeq ||
                pending.OverrideBuffInstanceId != spec.OverrideBuffInstanceId)
            {
                return BattleCommandResult.StaleOperation;
            }

            if (command.Type == BattleCommandType.CancelAbility || spec.Ability.InputTrigger == AbilityInputTrigger.Hold)
            {
                if (command.Target.Kind != BattleTargetKind.None)
                {
                    return BattleCommandResult.InvalidTarget;
                }
                hero.Intent.AbilityIntent = null;
                if (hero.Action.Instance is AbilityInstance instance && instance.CommandSeq == pending.CommandSeq)
                {
                    if (hero.Action.Current.Phase == AbilityPhase.Holding)
                    {
                        AbilityInstanceHandler.Recover(hero, instance, Battle.Time);
                    }
                    else
                    {
                        hero.Action.End();
                    }
                }
                return BattleCommandResult.Accepted;
            }

            // 已匹配的蓄力松手即结束按住。最终目标不合法时不产生新的待施法意图。
            var final = _targeting.ResolveTarget(hero, spec, command.Target);
            target = final;
            bool valid = final.Status != BattleTargetStatus.Invalid;
            hero.Intent.AbilityIntent = valid
                ? new BattleAbilityIntent(sequence, command, final.Target, releasedOverride: pending.OverrideBuffInstanceId)
                : null;
            return valid ? BattleCommandResult.Accepted : BattleCommandResult.InvalidTarget;
        }

        private static BattleCommandResult ApplyMovement(BattleHero hero, in BattleMoveIntent move)
        {
            if (move.IsZero && !hero.Intent.MoveIntent.IsZero)
            {
                // 同帧回中再起步也要结束上一段方向积分，回中不取消能力意图。
                if (hero.Movement.Control == BattleMovementControl.Manual)
                {
                    hero.Movement.Stop();
                }
            }
            else if (!move.IsZero && hero.Intent.MoveIntent.IsZero)
            {
                // 仅起步参与意图冲突，持续转向保留移动中建立的能力意图。
                var result = BattleCommandArbiter.Evaluate(hero, BattleOperation.Move, BattleTarget.None, default,
                    out var conflict, out var action);
                if (result != BattleCommandResult.Accepted)
                {
                    return result;
                }
                // 本人预测也可用起步结束已确认的普攻，下一次权威恢复会重新仲裁未确认的起步。
                if (action == BattleActionConflict.Interrupt &&
                    (hero.SimulationMode == BattleEntitySimulationMode.Authority || hero.Action.Current.Slot == AbilitySlot.BasicAttack))
                {
                    hero.Action.End();
                }
                if (conflict == BattleIntentConflict.Clear)
                {
                    hero.Intent.AbilityIntent = null;
                }
            }
            hero.Intent.SetMove(move);
            return BattleCommandResult.Accepted;
        }

        /// <summary>仅在能力成功接管后调用，过期回调不能清除新意图。重复能力继续等待下一次激活。</summary>
        public void OnAbilityActivated(BattleHero hero, uint commandSeq)
        {
            if (hero.Intent.AbilityIntent is BattleAbilityIntent intent && intent.CommandSeq == commandSeq
                && hero.Abilities[intent.Slot].Ability.ActivationPolicy == AbilityActivationPolicy.Once)
            {
                hero.Intent.AbilityIntent = null;
            }
        }

        public void ClearControl(BattleEntityId executor)
        {
            if (_entities.TryGetEntity(executor, out var entity) && entity is BattleHero hero && hero.IsSimulated)
            {
                hero.Intent.Clear();
                if (hero.SimulationMode == BattleEntitySimulationMode.Authority)
                {
                    hero.Action.End();
                }
                Battle.Recorder?.Clear(executor, Battle.IsTicking);
                hero.Movement.LastChaseFailure = BattleChaseFailure.None;
                hero.Movement.Stop();
            }
        }
    }
}
