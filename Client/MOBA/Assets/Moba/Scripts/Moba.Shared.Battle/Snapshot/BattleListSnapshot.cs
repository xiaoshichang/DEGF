using System;
using System.Collections.Generic;
using System.IO;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>由 SG 生成的元素只含同步值。通过约束调用，基础值和结构体共用容器编解码。</summary>
    internal interface IBattleElement<T, TState> where TState : struct
    {
        void Capture(T source);
        T Restore(T target);
        BattleMask Compare(in TState previous);
        void Write(ref BattleWriter writer, in TState previous, BattleMask mask, bool full);
        void Read(ref BattleReader reader, bool full);
    }

    /// <summary>已发布的数组不再写入，未变化的帧可直接继承。新增的索引必须全部给出。</summary>
    internal readonly struct BattleListSnapshot<T, TState> where TState : struct, IBattleElement<T, TState>
    {
        private readonly TState[] _values;
        internal int Count => _values?.Length ?? 0;
        internal T this[int index] => _values[index].Restore(default);

        private BattleListSnapshot(TState[] values) => _values = values;

        internal static BattleListSnapshot<T, TState> Capture(List<T> source, int limit)
        {
            if (source.Count > limit)
            {
                throw new InvalidOperationException("Battle list exceeds its declared limit.");
            }
            var values = source.Count == 0 ? Array.Empty<TState>() : new TState[source.Count];
            for (int i = 0; i < values.Length; ++i)
            {
                values[i].Capture(source[i]);
            }
            return new BattleListSnapshot<T, TState>(values);
        }

        internal void Restore(List<T> target)
        {
            if (target.Count > _values.Length)
            {
                target.RemoveRange(_values.Length, target.Count - _values.Length);
            }
            for (int i = 0; i < _values.Length; ++i)
            {
                if (i == target.Count)
                {
                    target.Add(_values[i].Restore(default));
                }
                else
                {
                    target[i] = _values[i].Restore(target[i]);
                }
            }
        }

        internal bool Same(BattleListSnapshot<T, TState> previous)
        {
            if (_values.Length != previous._values.Length)
            {
                return false;
            }
            for (int i = 0; i < _values.Length; ++i)
            {
                if (_values[i].Compare(previous._values[i]).Any)
                {
                    return false;
                }
            }
            return true;
        }

        internal void Write(ref BattleWriter writer, BattleListSnapshot<T, TState> previous, bool full)
        {
            writer.WriteVarUInt32((uint)_values.Length);
            if (!full)
            {
                int count = 0;
                for (int i = 0; i < _values.Length; ++i)
                {
                    if (i >= previous._values.Length || _values[i].Compare(previous._values[i]).Any)
                    {
                        count++;
                    }
                }
                writer.WriteVarUInt32((uint)count);
            }
            for (int i = 0; i < _values.Length; ++i)
            {
                bool add = full || i >= previous._values.Length;
                var before = add ? default : previous._values[i];
                var mask = add ? default : _values[i].Compare(before);
                if (add || mask.Any)
                {
                    if (!full)
                    {
                        writer.WriteVarUInt32((uint)i);
                    }
                    _values[i].Write(ref writer, before, mask, add);
                }
            }
        }

        internal static BattleListSnapshot<T, TState> Read(ref BattleReader reader, BattleListSnapshot<T, TState> previous, bool full, int limit)
        {
            uint size = reader.ReadVarUInt32();
            if (size > limit)
            {
                throw new InvalidDataException("Invalid battle list length.");
            }
            int length = (int)size;
            int kept = full ? 0 : Math.Min(length, previous._values.Length);
            if (length - kept > reader.Remaining)
            {
                throw new InvalidDataException("Missing battle list data.");
            }
            var values = length == 0 ? Array.Empty<TState>() : new TState[length];
            if (kept > 0)
            {
                Array.Copy(previous._values, values, kept);
            }
            int count = full ? values.Length : reader.ReadCount(values.Length, 2);
            int last = -1;
            for (int i = 0; i < count; ++i)
            {
                uint raw = full ? (uint)i : reader.ReadVarUInt32();
                if (raw >= size || (int)raw <= last || raw > kept)
                {
                    throw new InvalidDataException("Invalid or missing battle list index.");
                }
                last = (int)raw;
                bool add = last == kept;
                values[last].Read(ref reader, add);
                if (add)
                {
                    kept++;
                }
            }
            if (kept != values.Length)
            {
                throw new InvalidDataException("Missing new battle list elements.");
            }
            return new BattleListSnapshot<T, TState>(values);
        }
    }
}
