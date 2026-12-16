using System;

namespace Moba.Battle
{
    public enum BattleSnapshotType : byte
    {
        Full = 0,
        Delta = 1
    }

    /// <summary>一个已完成的权威逻辑帧。差异帧以上一个服务端逻辑帧为基准，输入确认只属于接收者。</summary>
    public readonly struct BattleSnapshot
    {
        public BattleSnapshot(ulong serverTick, long serverTimeUs, uint lastProcessedCommandSeq,
            BattleSnapshotType type, ReadOnlyMemory<byte> payload)
        {
            ServerTick = serverTick;
            ServerTimeUs = serverTimeUs;
            LastProcessedCommandSeq = lastProcessedCommandSeq;
            Type = type;
            Payload = payload;
        }

        public ulong ServerTick { get; }
        public long ServerTimeUs { get; }
        public uint LastProcessedCommandSeq { get; }
        public BattleSnapshotType Type { get; }
        public ReadOnlyMemory<byte> Payload { get; }
    }
}
