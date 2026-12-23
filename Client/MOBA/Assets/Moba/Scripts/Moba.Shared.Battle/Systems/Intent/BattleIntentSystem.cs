using FixedTick;

namespace Moba.Battle
{
    /// <summary>按队列顺序仲裁操作，整帧输入处理完毕后统一提交手动方向。</summary>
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
            return result == BattleCommandResult.Accepted ? Apply(executor, input.CommandSeq, command, out target) : result;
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
            if (!_entities.TryGetEntity(executor, out var entity) || entity is not BattleHero hero || !hero.IsSimulated)
                return BattleCommandResult.InvalidExecutor;
            if (command.Type == BattleCommandType.MoveDirection)
                return ApplyMovement(hero, command.Movement);
            if (hero.SimulationMode != BattleEntitySimulationMode.Authority || !BattleTargetRules.IsAlive(hero))
                return BattleCommandResult.InvalidExecutor;

            var spec = hero.Abilities[command.Slot];
            if (command.Type is BattleCommandType.ReleaseAbility or BattleCommandType.CancelAbility)
                return FinishAbilityInput(hero, spec, sequence, command, out target);

            var trigger = spec.Ability.InputTrigger;
            var expected = trigger == AbilityInputTrigger.Instant ? BattleCommandType.CastAbility : BattleCommandType.BeginAbility;
            if (command.Type != expected) return BattleCommandResult.InvalidCommand;

            if (trigger == AbilityInputTrigger.Charge)
            {
                if (command.Target.Kind != BattleTargetKind.None) return BattleCommandResult.InvalidTarget;
            }
            else
            {
                target = _targeting.ResolveTarget(hero, spec, command.Target);
                if (target.Value.Status == BattleTargetStatus.Invalid) return BattleCommandResult.InvalidTarget;
            }

            var operation = hero.Definition.ConflictRules.Operation(spec.Ability);
            var resolved = target?.Target ?? BattleTarget.None;
            var result = BattleCommandArbiter.Evaluate(hero, operation, resolved, out var conflict);
            if (result != BattleCommandResult.Accepted) return result;

            if (conflict == BattleIntentConflict.Clear)
                hero.Intent.AbilityIntent = null;
            else if (conflict == BattleIntentConflict.Replace)
                hero.Intent.AbilityIntent = new BattleAbilityIntent(sequence, command, resolved);
            if (operation == BattleOperation.Independent)
                IndependentRequested?.Invoke(hero, new BattleAbilityIntent(sequence, command, resolved));
            return BattleCommandResult.Accepted;
        }

        private BattleCommandResult FinishAbilityInput(BattleHero hero, AbilitySpec spec, uint sequence, in BattleCommand command,
            out BattleTargetResult? target)
        {
            target = null;
            if (hero.Intent.AbilityIntent is not BattleAbilityIntent pending || pending.Type != BattleCommandType.BeginAbility
                || pending.Slot != command.Slot || pending.CommandSeq != command.BeginCommandSeq)
                return BattleCommandResult.StaleOperation;

            if (command.Type == BattleCommandType.CancelAbility || spec.Ability.InputTrigger == AbilityInputTrigger.Hold)
            {
                if (command.Target.Kind != BattleTargetKind.None) return BattleCommandResult.InvalidTarget;
                hero.Intent.AbilityIntent = null;
                return BattleCommandResult.Accepted;
            }

            // 已匹配的蓄力松手即结束按住。最终目标不合法时不产生新的待施法意图。
            var final = _targeting.ResolveTarget(hero, spec, command.Target);
            target = final;
            bool valid = final.Status != BattleTargetStatus.Invalid;
            hero.Intent.AbilityIntent = valid ? new BattleAbilityIntent(sequence, command, final.Target) : null;
            return valid ? BattleCommandResult.Accepted : BattleCommandResult.InvalidTarget;
        }

        private static BattleCommandResult ApplyMovement(BattleHero hero, in BattleMoveIntent move)
        {
            if (move.IsZero)
            {
                // 同帧回中再起步也必须丢弃旧积分余数。回中不会中止路径移动。
                hero.Movement.SetDirection(0, 0);
            }
            else
            {
                var result = BattleCommandArbiter.Evaluate(hero, BattleOperation.Move, BattleTarget.None, out var conflict);
                if (result != BattleCommandResult.Accepted) return result;
                if (conflict == BattleIntentConflict.Clear) hero.Intent.AbilityIntent = null;
            }
            hero.Intent.SetMove(move);
            return BattleCommandResult.Accepted;
        }

        /// <summary>仅在能力成功接管后调用，过期回调不能清除新意图。重复能力继续等待下一次激活。</summary>
        public void OnAbilityActivated(BattleHero hero, uint commandSeq)
        {
            if (hero.Intent.AbilityIntent is BattleAbilityIntent intent && intent.CommandSeq == commandSeq
                && hero.Abilities[intent.Slot].Ability.ActivationPolicy == AbilityActivationPolicy.Once)
                hero.Intent.AbilityIntent = null;
        }

        public void ClearControl(BattleEntityId executor)
        {
            if (_entities.TryGetEntity(executor, out var entity) && entity is BattleHero hero && hero.IsSimulated)
            {
                hero.Intent.Clear();
                hero.Movement.Stop();
            }
        }

        public override void FixedTick(in FixedFrameContext context)
        {
            var entities = _entities.Entities;
            for (int i = 0; i < entities.Count; i++)
            {
                if (entities[i] is BattleHero hero && hero.IsSimulated)
                {
                    if (hero.SimulationMode == BattleEntitySimulationMode.Authority && hero.Intent.AbilityIntent is BattleAbilityIntent intent)
                    {
                        // 目标失效只撤销当前意图。没有新的输入时不转火，RequiresChase 也不驱动移动。
                        if (!BattleTargetRules.IsAlive(hero)
                            || (intent.Target.Kind is BattleTargetKind.Entity or BattleTargetKind.EntityPair
                                && _targeting.ValidateTarget(hero, hero.Abilities[intent.Slot], intent.Target).Status == BattleTargetStatus.Invalid))
                            hero.Intent.AbilityIntent = null;
                    }
                    var move = hero.Intent.MoveIntent;
                    hero.Movement.SetDirection(move.DirectionX, move.DirectionY);
                }
            }
        }
    }
}
