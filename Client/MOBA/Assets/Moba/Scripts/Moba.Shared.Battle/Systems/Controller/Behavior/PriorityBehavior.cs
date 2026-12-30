using System;

namespace Moba.Battle
{
    /// <summary>按声明顺序决策。只有 Pass 继续尝试，Keep 显式保留当前行为。</summary>
    public sealed class PriorityBehavior : IAIBehavior
    {
        private readonly IAIBehavior[] _children;

        public PriorityBehavior(params IAIBehavior[] children)
        {
            if (children == null || children.Length == 0 || Array.Exists(children, child => child == null))
            {
                throw new ArgumentException("Priority behavior requires non-null children.", nameof(children));
            }
            _children = (IAIBehavior[])children.Clone();
        }

        public AIDecision Decide(in AIContext context)
        {
            foreach (var child in _children)
            {
                var decision = child.Decide(context);
                if (decision.Kind != AIDecisionKind.Pass)
                {
                    return decision;
                }
            }
            return AIDecision.Pass;
        }
    }
}
