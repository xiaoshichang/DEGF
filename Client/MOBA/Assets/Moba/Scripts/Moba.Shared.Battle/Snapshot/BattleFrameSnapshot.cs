using System;

namespace Moba.Battle
{
    public enum BattleFrameSnapshotType : byte
    {
        Full = 0,
        Delta = 1
    }

    /// <summary>一个已完成的权威逻辑帧。差异帧以上一个服务端逻辑帧为基准，输入确认只属于接收者。</summary>
    public readonly struct BattleFrameSnapshot
    {
        public BattleFrameSnapshot(ulong serverFrameID, long serverTimeUs, uint lastProcessedCommandSeq,
            BattleFrameSnapshotType type, ReadOnlyMemory<byte> payload)
        {
            ServerFrameID = serverFrameID;
            ServerTimeUs = serverTimeUs;
            LastProcessedCommandSeq = lastProcessedCommandSeq;
            Type = type;
            Payload = payload;
        }

        public ulong ServerFrameID { get; }
        public long ServerTimeUs { get; }
        public uint LastProcessedCommandSeq { get; }
        public BattleFrameSnapshotType Type { get; }
        public ReadOnlyMemory<byte> Payload { get; }
    }
}
