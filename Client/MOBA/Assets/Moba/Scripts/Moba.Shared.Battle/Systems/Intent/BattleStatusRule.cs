using System.Collections.Generic;

namespace Moba.Battle
{
    public enum BattleStatusKind { Root, Silence, Disarm, Stun, Sleep, Fear, Charm, Taunt, Knockback, Knockup, Slow, Blind }
    public enum BlockedIntentPolicy { Keep, Suspend, Clear }

    /// <summary>单个状态对操作、待处理意图和当前动作的限制。多个状态分别判断后合并。</summary>
    public sealed class BattleStatusRule
    {
        public bool BlockMove { get; }
        public bool BlockAttack { get; }
        public bool BlockSkill { get; }
        public BattleTagContainer BlockedTags { get; }
        public BlockedIntentPolicy Policy { get; }
        private readonly HashSet<(AbilityType, AbilityPhase)> _interrupts;

        public BattleStatusRule(bool move, bool attack, bool skill, BattleTagContainer tags, BlockedIntentPolicy policy,
            IEnumerable<(AbilityType, AbilityPhase)> interrupts)
        {
            BlockMove = move;
            BlockAttack = attack;
            BlockSkill = skill;
            BlockedTags = tags;
            Policy = policy;
            _interrupts = new HashSet<(AbilityType, AbilityPhase)>(interrupts);
        }

        public bool Blocks(BattleOperation operation, in BattleTagContainer tags) => operation switch
        {
            BattleOperation.Move => BlockMove,
            BattleOperation.BasicAttack => BlockAttack,
            _ => BlockSkill || tags.HasAny(BlockedTags)
        };

        public bool Interrupts(AbilityType type, AbilityPhase phase) => _interrupts.Contains((type, phase));
    }
}
