using System;

namespace Moba.Client
{
    /// <summary>权威帧的只读视图。英雄状态仅在该帧仍在历史中时有效。</summary>
    public readonly struct AuthoritativeFrameInfo
    {
        private readonly BattleHeroState[] _heroes;

        internal AuthoritativeFrameInfo(ulong serverFrameID, long serverTimeUs, uint lastProcessedCommandSeq,
            BattleHeroState[] heroes)
        {
            ServerFrameID = serverFrameID;
            ServerTimeUs = serverTimeUs;
            LastProcessedCommandSeq = lastProcessedCommandSeq;
            _heroes = heroes;
        }

        public ulong ServerFrameID { get; }
        public long ServerTimeUs { get; }
        public uint LastProcessedCommandSeq { get; }
        public ReadOnlySpan<BattleHeroState> Heroes => _heroes;
    }
}
