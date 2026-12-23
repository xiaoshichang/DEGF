using FixedTick;

namespace Moba.Battle
{
    /// <summary>按队列顺序仲裁操作，整帧输入处理完毕后统一提交手动方向。</summary>
    public sealed class BattleIntentSystem : BattleSystem
    {
        private BattleEntitySystem _entities;

        protected override void OnInit() => _entities = Battle.GetSystem<BattleEntitySystem>();
        /// <summary>独立请求按指令顺序交付，不占用待激活槽，也不跨帧排队。</summary>
        public event System.Action<BattleHero, BattleAbilityIntent> IndependentRequested;

        protected override void OnUnInit()
        {
            IndependentRequested = null;
            _entities = null;
        }

        public BattleCommandResult ProcessInput(BattleEntityId executor, in BattleInput input)
        {
            var result = BattleCommandCodec.Decode(input, out var command);
            return result == BattleCommandResult.Accepted ? Apply(executor, input.CommandSeq, command) : result;
        }

        /// <summary>本地逻辑可直接提交强类型指令，沿用同一套校验与冲突规则。</summary>
        public BattleCommandResult ProcessCommand(BattleEntityId executor, uint commandSeq, in BattleCommand command)
        {
            var result = command.Validate(commandSeq);
            return result == BattleCommandResult.Accepted ? Apply(executor, commandSeq, command) : result;
        }

        private BattleCommandResult Apply(BattleEntityId executor, uint sequence, in BattleCommand command)
        {
            if (!_entities.TryGetEntity(executor, out var entity) || entity is not BattleHero hero || !hero.IsSimulated)
                return BattleCommandResult.InvalidExecutor;
            if (command.Type != BattleCommandType.MoveDirection && hero.SimulationMode != BattleEntitySimulationMode.Authority)
                return BattleCommandResult.InvalidExecutor;

            var result = BattleCommandArbiter.Evaluate(hero, command, out var conflict, out var operation);
            if (result != BattleCommandResult.Accepted) return result;

            if (command.Type == BattleCommandType.MoveDirection)
            {
                hero.Intent.SetMove(command.Movement);
                // 同帧回中再起步也必须丢弃旧积分余数。回中不会中止路径移动。
                if (command.Movement.IsZero) hero.Movement.SetDirection(0, 0);
            }
            if (conflict == BattleIntentConflict.Clear)
                hero.Intent.AbilityIntent = null;
            else if (conflict == BattleIntentConflict.Replace)
                hero.Intent.AbilityIntent = new BattleAbilityIntent(sequence, command);
            if (operation == BattleOperation.Independent)
                IndependentRequested?.Invoke(hero, new BattleAbilityIntent(sequence, command));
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
                    var move = hero.Intent.MoveIntent;
                    hero.Movement.SetDirection(move.DirectionX, move.DirectionY);
                }
            }
        }
    }
}
