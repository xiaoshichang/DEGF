using System;

namespace Moba.Battle
{
    /// <summary>单局一帧的状态与事件。只有英雄状态参与差异继承、代理恢复和预测校正。</summary>
    public sealed class BattleFrameState
    {
        internal readonly BattleHeroState[] HeroStates = new BattleHeroState[BattleSeat.Capacity];

        internal BattleEvent[] FrameEvents = Array.Empty<BattleEvent>();
        public ReadOnlySpan<BattleEvent> Events => FrameEvents;

        public Guid BattleId { get; internal set; }
        public ulong FrameID { get; internal set; }
        public ReadOnlySpan<BattleHeroState> Heroes => HeroStates;
    }
}
