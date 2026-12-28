using System.IO;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>普通组件只使用首个字。超过 64 项时，按 64 位分段，尾段按实际宽度编码。</summary>
    internal struct BattleMask
    {
        private ulong _first;
        private ulong[] _extra;
        internal bool Any => _first != 0 || _extra != null;

        internal void Set(int index, int count)
        {
            if (index < 64)
            {
                _first |= 1UL << index;
                return;
            }
            _extra ??= new ulong[(count - 1) / 64];
            _extra[index / 64 - 1] |= 1UL << (index % 64);
        }

        internal bool Has(int index) => (Word(index / 64) & (1UL << (index % 64))) != 0;

        private ulong Word(int i) => i == 0 ? _first : _extra?[i - 1] ?? 0;

        internal void Write(ref BattleWriter writer, int count)
        {
            if (count == 1)
            {
                return;
            }
            for (int i = 0; count > 0; i++, count -= 64)
            {
                ulong word = Word(i);
                if (count <= 8)
                {
                    writer.WriteByte((byte)word);
                }
                else if (count <= 16)
                {
                    writer.WriteUInt16((ushort)word);
                }
                else if (count <= 32)
                {
                    writer.WriteUInt32((uint)word);
                }
                else
                {
                    writer.WriteUInt64(word);
                }
            }
        }

        internal static BattleMask Read(ref BattleReader reader, int count)
        {
            if (count == 1)
            {
                return new BattleMask { _first = 1 };
            }
            var mask = new BattleMask();
            for (int i = 0; i * 64 < count; ++i)
            {
                int bits = count - i * 64;
                ulong word = bits <= 8 ? reader.ReadByte() : bits <= 16 ? reader.ReadUInt16()
                    : bits <= 32 ? reader.ReadUInt32() : reader.ReadUInt64();
                if (bits < 64 && (word >> bits) != 0)
                {
                    throw new InvalidDataException("Unknown battle property mask bits.");
                }
                if (i == 0)
                {
                    mask._first = word;
                }
                else if (word != 0)
                {
                    mask._extra ??= new ulong[(count - 1) / 64];
                    mask._extra[i - 1] = word;
                }
            }
            if (!mask.Any)
            {
                throw new InvalidDataException("Empty battle property mask.");
            }
            return mask;
        }
    }
}
