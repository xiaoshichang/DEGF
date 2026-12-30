using System;

namespace Moba.Battle
{
    /// <summary>单局一帧的状态与事件。英雄与动态集合共用同一差异基准。</summary>
    public sealed class BattleFrameState
    {
        internal readonly BattleHeroState[] HeroStates = new BattleHeroState[BattleSeat.Capacity];

        internal BattleEvent[] FrameEvents = Array.Empty<BattleEvent>();
        public ReadOnlySpan<BattleEvent> Events => FrameEvents;

        public BattleWorldState World { get; internal set; }
        public Guid BattleId { get; internal set; }
        public ulong FrameID { get; internal set; }
        public ReadOnlySpan<BattleHeroState> Heroes => HeroStates;
    }
}
