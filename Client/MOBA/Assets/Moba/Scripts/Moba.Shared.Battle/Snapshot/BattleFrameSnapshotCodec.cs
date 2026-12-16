using System;
using System.IO;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>外层 RPC 携带 BattleId。每帧只有一个快照头，剩余字节全部属于玩法状态。</summary>
    public static class BattleFrameSnapshotCodec
    {
        private static bool IsValidHeader(ulong serverFrameID, long timeUs, BattleFrameSnapshotType type)
        {
            return serverFrameID > 0 && timeUs >= 0 && type is BattleFrameSnapshotType.Full or BattleFrameSnapshotType.Delta;
        }

        public static bool TryEncode(in BattleFrameSnapshot snapshot, out byte[] message)
        {
            message = null;
            if (!IsValidHeader(snapshot.ServerFrameID, snapshot.ServerTimeUs, snapshot.Type))
            {
                return false;
            }

            // VarUInt64、Int64、VarUInt32 和类型字节，按实际头长计算剩余预算。
            Span<byte> header = stackalloc byte[10 + 8 + 5 + 1];
            var writer = new BattleWriter(header);
            writer.WriteVarUInt64(snapshot.ServerFrameID);
            writer.WriteInt64(snapshot.ServerTimeUs);
            writer.WriteVarUInt32(snapshot.LastProcessedCommandSeq);
            writer.WriteByte((byte)snapshot.Type);
            if (snapshot.Payload.Length > BattleMessageLimits.MaxStateBytes - writer.WrittenCount)
            {
                return false;
            }

            message = new byte[writer.WrittenCount + snapshot.Payload.Length];
            writer.WrittenSpan.CopyTo(message);
            snapshot.Payload.Span.CopyTo(message.AsSpan(writer.WrittenCount));
            return true;
        }

        /// <summary>只解码公共头。成功后 Payload 引用原 RPC 数组，玩法按快照类型验证并应用。</summary>
        public static bool TryDecode(byte[] message, out BattleFrameSnapshot snapshot)
        {
            snapshot = default;
            if (!BattleMessageLimits.IsValidState(message))
            {
                return false;
            }

            try
            {
                var reader = new BattleReader(message);
                ulong serverFrameID = reader.ReadVarUInt64();
                long timeUs = reader.ReadInt64();
                uint ack = reader.ReadVarUInt32();
                var type = (BattleFrameSnapshotType)reader.ReadByte();
                if (!IsValidHeader(serverFrameID, timeUs, type))
                {
                    return false;
                }

                snapshot = new BattleFrameSnapshot(serverFrameID, timeUs, ack, type, message.AsMemory(message.Length - reader.Remaining));
                return true;
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }
    }
}
