using System;
using System.Collections.Generic;
using System.IO;

namespace Moba.Battle
{
    public enum ForcedBehavior { None, Taunt, Charm, Fear, Disable, ForcedMovement }
    public enum BlockedIntentPolicy { Keep, Suspend, Clear }

    /// <summary>单个状态对操作、待处理意图和当前动作的限制。多个状态分别判断后合并。</summary>
    public sealed class BattleStatusRule
    {
        // 顺序对应召唤物快照 Flags 的低位，不能随词典编号或规则表行序改变。
        private static readonly BattleTag[] ControlTags =
        {
            BattleTags.State_Control_Root, BattleTags.State_Control_Silence, BattleTags.State_Control_Disarm,
            BattleTags.State_Control_Stun, BattleTags.State_Control_Sleep, BattleTags.State_Control_Fear,
            BattleTags.State_Control_Charm, BattleTags.State_Control_Taunt, BattleTags.State_Control_Knockback,
            BattleTags.State_Control_Knockup, BattleTags.State_Control_Slow, BattleTags.State_Control_Blind,
        };

        public static ReadOnlySpan<BattleTag> Controls => ControlTags;

        public static bool IsControl(BattleTag tag) => Controls.IndexOf(tag) >= 0;

        public static BattleTag ParseTag(string name)
        {
            var tag = BattleTagRegistry.Get(name);
            if (!IsControl(tag))
            {
                throw new InvalidDataException($"控制规则需要具体的 State.Control 标签，当前为 {name}。");
            }
            return tag;
        }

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
