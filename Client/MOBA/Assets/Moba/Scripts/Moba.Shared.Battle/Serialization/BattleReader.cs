using System;
using System.Buffers.Binary;
using System.IO;
using FixedNumerics;

namespace Moba.Battle.Serialization
{
    /// <summary>顺序读取单个战斗载荷。数据不合法时抛出 InvalidDataException，调用方应丢弃整包。</summary>
    public ref struct BattleReader
    {
        private ReadOnlySpan<byte> _remaining;

        public BattleReader(ReadOnlySpan<byte> payload)
        {
            _remaining = payload;
        }

        public int Remaining => _remaining.Length;
        public bool End => _remaining.IsEmpty;

        /// <summary>返回原载荷的切片，不读取长度前缀，不复制数据。</summary>
        public ReadOnlySpan<byte> ReadBytes(int count)
        {
            if (count < 0 || count > Remaining)
            {
                throw new InvalidDataException("Invalid or truncated battle field.");
            }

            var bytes = _remaining.Slice(0, count);
            _remaining = _remaining.Slice(count);
            return bytes;
        }

        public byte ReadByte() => ReadBytes(1)[0];

        public bool ReadBool() => ReadByte() switch
        {
            0 => false,
            1 => true,
            _ => throw new InvalidDataException("Invalid battle boolean.")
        };

        public short ReadInt16() => BinaryPrimitives.ReadInt16BigEndian(ReadBytes(2));
        public ushort ReadUInt16() => BinaryPrimitives.ReadUInt16BigEndian(ReadBytes(2));
        public int ReadInt32() => BinaryPrimitives.ReadInt32BigEndian(ReadBytes(4));
        public uint ReadUInt32() => BinaryPrimitives.ReadUInt32BigEndian(ReadBytes(4));
        public long ReadInt64() => BinaryPrimitives.ReadInt64BigEndian(ReadBytes(8));
        public ulong ReadUInt64() => BinaryPrimitives.ReadUInt64BigEndian(ReadBytes(8));

        public uint ReadVarUInt32() => (uint)ReadVarUInt(28, 0x0F);
        public ulong ReadVarUInt64() => ReadVarUInt(63, 0x01);

        private ulong ReadVarUInt(int lastShift, byte maxLastByte)
        {
            ulong result = 0;
            for (int shift = 0; ; shift += 7)
            {
                byte current = ReadByte();
                // 第 5 或第 10 字节只剩 4 或 1 个有效位。先拒绝越界位和续位，再移位。
                if (shift == lastShift && current > maxLastByte)
                {
                    throw new InvalidDataException("Battle VarUInt exceeds its bit width.");
                }
                if (shift > 0 && current == 0)
                {
                    throw new InvalidDataException("Battle VarUInt has a redundant final byte.");
                }

                result |= (ulong)(current & 0x7F) << shift;
                if ((current & 0x80) == 0)
                {
                    return result;
                }
            }
        }

        public int ReadVarInt32()
        {
            uint value = ReadVarUInt32();
            return (int)(value >> 1) ^ -(int)(value & 1);
        }

        public long ReadVarInt64()
        {
            ulong value = ReadVarUInt64();
            return (long)(value >> 1) ^ -(long)(value & 1);
        }

        /// <summary>在分配或遍历之前，按字段上限和每个元素的最小编码长度校验数量。</summary>
        public int ReadCount(int maxCount, int minElementBytes = 1)
        {
            if (maxCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxCount));
            }
            if (minElementBytes <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(minElementBytes));
            }

            uint count = ReadVarUInt32();
            if (count > maxCount || count > Remaining / minElementBytes)
            {
                throw new InvalidDataException("Battle element count exceeds the field limit or remaining payload.");
            }
            return (int)count;
        }

        public FixedPoint ReadFixedInt16(int unitsPerWorldUnit) => BattleQuantization.Dequantize(ReadInt16(), unitsPerWorldUnit);
        public FixedPoint ReadFixedInt32(int unitsPerWorldUnit) => BattleQuantization.Dequantize(ReadInt32(), unitsPerWorldUnit);

        public FixedVector2 ReadVector2Int16(int unitsPerWorldUnit)
        {
            return new FixedVector2(ReadFixedInt16(unitsPerWorldUnit), ReadFixedInt16(unitsPerWorldUnit));
        }

        public FixedVector2 ReadVector2Int32(int unitsPerWorldUnit)
        {
            return new FixedVector2(ReadFixedInt32(unitsPerWorldUnit), ReadFixedInt32(unitsPerWorldUnit));
        }

        /// <summary>完整消息解码后、提交业务数据前调用。子结构读取结束时不调用。</summary>
        public void RequireEnd()
        {
            if (!End)
            {
                throw new InvalidDataException("Unexpected trailing bytes in battle payload.");
            }
        }
    }
}
