using System;

namespace Moba.Battle
{
    /// <summary>单局一帧可恢复的逻辑数据。连续差异从前一帧继承，输入确认和本地模拟模式均不参与恢复。</summary>
    public sealed class BattleFrameState
    {
        internal readonly BattleHeroState[] HeroStates = new BattleHeroState[BattleSeat.Capacity];

        public Guid BattleId { get; internal set; }
        public ulong FrameID { get; internal set; }
        public ReadOnlySpan<BattleHeroState> Heroes => HeroStates;
    }
}
