using System;
using System.IO;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>外层 RPC 携带 BattleId。每帧只有一个快照头，剩余字节属于玩法状态和当步事件。</summary>
    public static class BattleFrameSnapshotCodec
    {
        private static bool IsValidHeader(ulong serverFrameID, long timeUs, uint ack, sbyte margin, BattleFrameSnapshotType type)
        {
            return serverFrameID > 0 && timeUs >= 0 && type is BattleFrameSnapshotType.Full or BattleFrameSnapshotType.Delta
                && (margin == BattleFrameSnapshot.NoInputMargin || (ack != 0 && margin <= BattleInput.MaxFutureFrames));
        }

        public static bool TryEncode(in BattleFrameSnapshot snapshot, out byte[] message)
        {
            message = null;
            if (!IsValidHeader(snapshot.ServerFrameID, snapshot.ServerTimeUs, snapshot.LastProcessedCommandSeq, snapshot.InputArrivalMargin, snapshot.Type))
            {
                return false;
            }

            Span<byte> header = stackalloc byte[BattleMessageLimits.MaxStateHeaderBytes];
            var writer = new BattleWriter(header);
            writer.WriteVarUInt64(snapshot.ServerFrameID);
            writer.WriteInt64(snapshot.ServerTimeUs);
            writer.WriteVarUInt32(snapshot.LastProcessedCommandSeq);
            writer.WriteByte(unchecked((byte)snapshot.InputArrivalMargin));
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
                sbyte margin = unchecked((sbyte)reader.ReadByte());
                var type = (BattleFrameSnapshotType)reader.ReadByte();
                if (!IsValidHeader(serverFrameID, timeUs, ack, margin, type))
                {
                    return false;
                }

                snapshot = new BattleFrameSnapshot(serverFrameID, timeUs, ack, margin, type, message.AsMemory(message.Length - reader.Remaining));
                return true;
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }
    }
}
