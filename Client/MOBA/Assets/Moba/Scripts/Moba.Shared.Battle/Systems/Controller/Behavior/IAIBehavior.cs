namespace Moba.Battle
{
    /// <summary>行为只读取当帧上下文，提交指令与分配序号由控制器负责。</summary>
    public interface IAIBehavior
    {
        AIDecision Decide(in AIContext context);
    }

    public enum AIDecisionKind { Pass, Keep, Command }

    public readonly struct AIDecision
    {
        public AIDecisionKind Kind { get; }
        public BattleCommand Command { get; }

        private AIDecision(AIDecisionKind kind, BattleCommand command = default)
        {
            Kind = kind;
            Command = command;
        }

        public static AIDecision Pass => default;
        public static AIDecision Keep => new(AIDecisionKind.Keep);
        public static AIDecision FromCommand(BattleCommand command) => new(AIDecisionKind.Command, command);
    }
}
