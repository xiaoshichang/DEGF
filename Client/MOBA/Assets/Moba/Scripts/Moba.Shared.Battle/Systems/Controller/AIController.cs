using System;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>每个逻辑步最多提交一条指令。控制仲裁接管期间暂停决策，不缓存被拒绝的指令。</summary>
    public sealed class AIController : BattleController
    {
        private readonly IAIBehavior _behavior;
        private uint _sequence;

        public AIController(IAIBehavior behavior)
        {
            _behavior = behavior ?? throw new ArgumentNullException(nameof(behavior));
        }

        protected internal override void FixedTick(in FixedFrameContext context)
        {
            if (!Unit.Life.IsAlive || Unit.Controls.HasForcedBehavior)
            {
                return;
            }
            var decision = _behavior.Decide(new AIContext(Unit, context.FrameID));
            if (decision.Kind == AIDecisionKind.Command)
            {
                Intents.ProcessCommand(Unit.Id, checked(++_sequence), decision.Command);
            }
        }
    }
}
