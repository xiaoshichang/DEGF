using System;
using System.IO;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>一次 RPC 携带一条指令，按序写入 VarUInt32 序号、VarUInt64 建议执行帧、类型字节和剩余参数。</summary>
    public static class BattleInputCodec
    {
        public static bool TryEncode(uint commandSeq, ulong targetFrameID, byte commandType, ReadOnlySpan<byte> payload, out byte[] message)
        {
            return TryEncode(commandSeq, targetFrameID, commandType, payload, out message, out _);
        }

        /// <summary>编码后的指令引用同一个消息数组，发送后可直接保留到收到确认。</summary>
        public static bool TryEncode(uint commandSeq, ulong targetFrameID, byte commandType, ReadOnlySpan<byte> payload,
            out byte[] message, out BattleInput input)
        {
            // 序号最长 5 字节，建议执行帧最长 10 字节，类型固定 1 字节。按实际头长分配消息。
            Span<byte> header = stackalloc byte[16];
            var writer = new BattleWriter(header);
            writer.WriteVarUInt32(commandSeq);
            writer.WriteVarUInt64(targetFrameID);
            writer.WriteByte(commandType);
            if (commandSeq == 0 || payload.Length > BattleMessageLimits.MaxInputBytes - writer.WrittenCount)
            {
                message = null;
                input = default;
                return false;
            }

            message = new byte[writer.WrittenCount + payload.Length];
            writer.WrittenSpan.CopyTo(message);
            payload.CopyTo(message.AsSpan(writer.WrittenCount));
            input = new BattleInput(commandSeq, targetFrameID, commandType, message.AsMemory(writer.WrittenCount));
            return true;
        }

        /// <summary>成功时参数引用本次 RPC 的独立字节数组，队列消费前不得复用或改写。</summary>
        public static bool TryDecode(byte[] message, out BattleInput input)
        {
            input = default;
            if (!BattleMessageLimits.IsValidInput(message))
            {
                return false;
            }

            try
            {
                var reader = new BattleReader(message);
                uint commandSeq = reader.ReadVarUInt32();
                ulong targetFrameID = reader.ReadVarUInt64();
                byte commandType = reader.ReadByte();
                if (commandSeq == 0)
                {
                    return false;
                }

                input = new BattleInput(commandSeq, targetFrameID, commandType, message.AsMemory(message.Length - reader.Remaining));
                return true;
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }
    }
}
