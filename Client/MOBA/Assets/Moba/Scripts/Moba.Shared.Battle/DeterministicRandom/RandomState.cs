using System;
using System.Buffers.Binary;

namespace ShareLibrary.Randomness
{
    /// <summary>不可变的序列快照。请通过 CaptureState 或 ReadFrom 创建，默认值无效。</summary>
    public readonly struct RandomState
    {
        // 小端字节序：ASCII "P32"、版本 1、64 位状态、64 位奇数增量。
        private const uint Header = 0x01323350;
        public const int EncodedSize = 20;

        internal ulong State { get; }
        internal ulong Increment { get; }

        internal RandomState(ulong state, ulong increment)
        {
            State = state;
            Increment = increment;
        }

        internal void EnsureValid()
        {
            if (Increment == 0)
            {
                throw new InvalidOperationException("An uninitialized random state cannot be used.");
            }
        }

        /// <summary>写入目标缓冲区的前 EncodedSize 字节，其余字节保持原样。</summary>
        public void WriteTo(Span<byte> destination)
        {
            EnsureValid();
            if (destination.Length < EncodedSize)
            {
                throw new ArgumentException("The buffer is too small for a random state.", nameof(destination));
            }
            BinaryPrimitives.WriteUInt32LittleEndian(destination, Header);
            BinaryPrimitives.WriteUInt64LittleEndian(destination.Slice(4), State);
            BinaryPrimitives.WriteUInt64LittleEndian(destination.Slice(12), Increment);
        }

        /// <summary>解码一条完整快照，拒绝未知格式、错误长度或非法随机流。</summary>
        public static RandomState ReadFrom(ReadOnlySpan<byte> source)
        {
            if (source.Length != EncodedSize || BinaryPrimitives.ReadUInt32LittleEndian(source) != Header)
            {
                throw new FormatException("Invalid random state size, algorithm or version.");
            }
            ulong increment = BinaryPrimitives.ReadUInt64LittleEndian(source.Slice(12));
            if ((increment & 1UL) == 0)
            {
                throw new FormatException("A PCG32 increment must be odd.");
            }
            return new RandomState(BinaryPrimitives.ReadUInt64LittleEndian(source.Slice(4)), increment);
        }
    }
}
