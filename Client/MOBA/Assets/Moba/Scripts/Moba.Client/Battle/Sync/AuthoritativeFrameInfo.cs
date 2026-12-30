using System;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>权威帧的只读视图。英雄状态仅在该帧仍在历史中时有效。</summary>
    public readonly struct AuthoritativeFrameInfo
    {
        internal AuthoritativeFrameInfo(BattleFrameState state, long serverTimeUs, uint lastProcessedCommandSeq)
        {
            ServerFrameID = state.FrameID;
            ServerTimeUs = serverTimeUs;
            LastProcessedCommandSeq = lastProcessedCommandSeq;
            State = state;
        }

        public ulong ServerFrameID { get; }
        public long ServerTimeUs { get; }
        public uint LastProcessedCommandSeq { get; }
        internal BattleFrameState State { get; }
        public BattleWorldState World => State.World;
        public ReadOnlySpan<BattleEvent> Events => State.Events;
        public ReadOnlySpan<BattleHeroState> Heroes => State.Heroes;
    }
}
