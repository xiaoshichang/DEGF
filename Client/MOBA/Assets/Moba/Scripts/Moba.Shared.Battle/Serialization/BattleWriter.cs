using System;
using System.Buffers.Binary;
using FixedNumerics;

namespace Moba.Battle.Serialization
{
    /// <summary>按协议顺序写入调用方提供的缓冲区。写入失败时丢弃本包，禁止发送部分结果。</summary>
    public ref struct BattleWriter
    {
        private readonly Span<byte> _buffer;
        private int _offset;

        public BattleWriter(Span<byte> buffer)
        {
            _buffer = buffer;
            _offset = 0;
        }

        public int WrittenCount => _offset;
        public int Remaining => _buffer.Length - _offset;
        public ReadOnlySpan<byte> WrittenSpan => _buffer.Slice(0, _offset);

        private Span<byte> Reserve(int size)
        {
            if (size > Remaining)
            {
                throw new InvalidOperationException("Battle payload exceeds the destination buffer.");
            }

            var bytes = _buffer.Slice(_offset, size);
            _offset += size;
            return bytes;
        }

        public void WriteByte(byte value) => Reserve(1)[0] = value;
        public void WriteBool(bool value) => WriteByte(value ? (byte)1 : (byte)0);
        public void WriteInt16(short value) => BinaryPrimitives.WriteInt16BigEndian(Reserve(2), value);
        public void WriteUInt16(ushort value) => BinaryPrimitives.WriteUInt16BigEndian(Reserve(2), value);
        public void WriteInt32(int value) => BinaryPrimitives.WriteInt32BigEndian(Reserve(4), value);
        public void WriteUInt32(uint value) => BinaryPrimitives.WriteUInt32BigEndian(Reserve(4), value);
        public void WriteInt64(long value) => BinaryPrimitives.WriteInt64BigEndian(Reserve(8), value);
        public void WriteUInt64(ulong value) => BinaryPrimitives.WriteUInt64BigEndian(Reserve(8), value);

        /// <summary>只写入连续字节。变长字段由协议显式写入长度。</summary>
        public void WriteBytes(ReadOnlySpan<byte> value) => value.CopyTo(Reserve(value.Length));

        public void WriteVarUInt32(uint value) => WriteVarUInt64(value);

        /// <summary>每字节低 7 位承载数值，低位组在前，最高位表示后面还有字节。</summary>
        public void WriteVarUInt64(ulong value)
        {
            while (value >= 0x80)
            {
                WriteByte((byte)((value & 0x7F) | 0x80));
                value >>= 7;
            }
            WriteByte((byte)value);
        }

        // ZigZag 只重排位。转为无符号数时保留最高位，覆盖有符号整数的最小值。
        public void WriteVarInt32(int value) => WriteVarUInt32(unchecked((uint)((value << 1) ^ (value >> 31))));
        public void WriteVarInt64(long value) => WriteVarUInt64(unchecked((ulong)((value << 1) ^ (value >> 63))));

        /// <summary>按字段上限校验元素个数，再以 VarUInt32 写入。元素由调用方按序写入。</summary>
        public void WriteCount(int count, int maxCount)
        {
            if (count < 0 || count > maxCount)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }
            WriteVarUInt32((uint)count);
        }

        public void WriteFixedInt16(FixedPoint value, int unitsPerWorldUnit)
        {
            WriteInt16(checked((short)BattleQuantization.Quantize(value, unitsPerWorldUnit)));
        }

        public void WriteFixedInt32(FixedPoint value, int unitsPerWorldUnit)
        {
            WriteInt32(BattleQuantization.Quantize(value, unitsPerWorldUnit));
        }

        public void WriteVector2Int16(FixedVector2 value, int unitsPerWorldUnit)
        {
            WriteFixedInt16(value.X, unitsPerWorldUnit);
            WriteFixedInt16(value.Y, unitsPerWorldUnit);
        }

        public void WriteVector2Int32(FixedVector2 value, int unitsPerWorldUnit)
        {
            WriteFixedInt32(value.X, unitsPerWorldUnit);
            WriteFixedInt32(value.Y, unitsPerWorldUnit);
        }
    }
}
