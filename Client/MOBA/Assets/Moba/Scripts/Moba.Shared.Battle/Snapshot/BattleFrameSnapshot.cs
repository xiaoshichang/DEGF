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
        public const sbyte NoInputMargin = sbyte.MinValue;

        public BattleFrameSnapshot(ulong serverFrameID, long serverTimeUs, uint lastProcessedCommandSeq, sbyte inputArrivalMargin,
            BattleFrameSnapshotType type, ReadOnlyMemory<byte> payload)
        {
            ServerFrameID = serverFrameID;
            ServerTimeUs = serverTimeUs;
            LastProcessedCommandSeq = lastProcessedCommandSeq;
            InputArrivalMargin = inputArrivalMargin;
            Type = type;
            Payload = payload;
        }

        public ulong ServerFrameID { get; }
        public long ServerTimeUs { get; }
        public uint LastProcessedCommandSeq { get; }
        /// <summary>确认号对应的建议帧减去收包时最早可执行帧。负值表示迟到，NoInputMargin 表示无样本。</summary>
        public sbyte InputArrivalMargin { get; }
        public BattleFrameSnapshotType Type { get; }
        public ReadOnlyMemory<byte> Payload { get; }
    }
}
