using System.Collections.Generic;

namespace Moba.Battle
{
    public enum BattleStatusKind { Root, Silence, Disarm, Stun, Sleep, Fear, Charm, Taunt, Knockback, Knockup, Slow, Blind }
    public enum ForcedBehavior { None, Taunt, Charm, Fear, Disable, ForcedMovement }
    public enum BlockedIntentPolicy { Keep, Suspend, Clear }

    /// <summary>单个状态对操作、待处理意图和当前动作的限制。多个状态分别判断后合并。</summary>
    public sealed class BattleStatusRule
    {
        // 只开放已具备完整执行逻辑的控制。编辑器与技能图校验共用这份范围。
        public static bool SupportsBuff(BattleStatusKind kind) => kind is BattleStatusKind.Root or BattleStatusKind.Silence
            or BattleStatusKind.Disarm or BattleStatusKind.Stun or BattleStatusKind.Taunt or BattleStatusKind.Knockback or BattleStatusKind.Knockup
            or BattleStatusKind.Slow or BattleStatusKind.Blind or BattleStatusKind.Fear or BattleStatusKind.Sleep or BattleStatusKind.Charm;

        public ForcedBehavior Behavior { get; }
        internal bool RequiresSource => Behavior is ForcedBehavior.Taunt or ForcedBehavior.Charm;
        public int Priority { get; }
        public bool Dispellable { get; }
        public bool BlockMove { get; }
        public bool BlockAttack { get; }
        public bool BlockSkill { get; }
        public BattleTagContainer BlockedTags { get; }
        public BlockedIntentPolicy Policy { get; }
        private readonly HashSet<(AbilityType, AbilityPhase)> _interrupts;

        public BattleStatusRule(bool move, bool attack, bool skill, BattleTagContainer tags, BlockedIntentPolicy policy,
            IEnumerable<(AbilityType, AbilityPhase)> interrupts, int priority = 0, ForcedBehavior behavior = ForcedBehavior.None,
            bool dispellable = false)
        {
            Behavior = behavior;
            Priority = priority;
            Dispellable = dispellable;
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
