using FixedNumerics;

namespace Moba.Battle
{
    public enum BattleAnimationType : byte
    {
        Idle,
        Run,
        Death,
        Attack
    }

    /// <summary>序号在英雄内递增，零表示没有上一段动画。进入时间为开局后的逻辑秒。</summary>
    public struct BattleAnimationState
    {
        [BattleProperty] public BattleAnimationType Type;
        [BattleProperty] public uint Sequence;
        [BattleProperty] public uint ActionSequence;
        [BattleProperty] public FixedPoint StartTime;
    }

    public sealed partial class BattleEntityAnimationComponent : BattleEntityComponent
    {
        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAnimationState Current { get; private set; } = new() { Sequence = 1 };

        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAnimationState Previous { get; private set; }

        internal void RestoreSummon(BattleAnimationState state) => Current = state;

        internal void SetInitialDeath() => Current = new BattleAnimationState { Sequence = 1, Type = BattleAnimationType.Death };

        internal void Update(BattleAnimationType type, FixedPoint startTime, uint actionSequence = 0)
        {
            if (Current.Type == type && Current.ActionSequence == actionSequence &&
                (type != BattleAnimationType.Death || Current.StartTime == startTime))
            {
                return;
            }
            Previous = Current;
            Current = new BattleAnimationState
            {
                Type = type, ActionSequence = actionSequence,
                Sequence = checked(Previous.Sequence + 1), StartTime = startTime
            };
        }
    }
}
