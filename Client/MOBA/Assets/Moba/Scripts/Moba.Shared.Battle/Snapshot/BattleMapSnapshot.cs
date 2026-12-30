using System;
using System.Collections.Generic;
using System.IO;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    internal interface IBattleKey<TKey>
    {
        TKey Read(ref BattleReader reader);
        void Write(ref BattleWriter writer, TKey key);
    }

    internal readonly struct Int32Key : IBattleKey<int>
    {
        public int Read(ref BattleReader reader) => reader.ReadInt32();
        public void Write(ref BattleWriter writer, int key) => writer.WriteInt32(key);
    }

    internal readonly struct UInt32Key : IBattleKey<uint>
    {
        public uint Read(ref BattleReader reader) => reader.ReadUInt32();
        public void Write(ref BattleWriter writer, uint key) => writer.WriteUInt32(key);
    }

    internal readonly struct Int64Key : IBattleKey<long>
    {
        public long Read(ref BattleReader reader) => reader.ReadInt64();
        public void Write(ref BattleWriter writer, long key) => writer.WriteInt64(key);
    }

    internal readonly struct UInt64Key : IBattleKey<ulong>
    {
        public ulong Read(ref BattleReader reader) => reader.ReadUInt64();
        public void Write(ref BattleWriter writer, ulong key) => writer.WriteUInt64(key);
    }

    /// <summary>按整数 Key 排序，发布后只读。Delta 在新的副本上合并，不修改历史。</summary>
    internal readonly struct BattleMapSnapshot<TKey, TCodec, T, TState>
        where TKey : struct, IComparable<TKey>
        where TCodec : struct, IBattleKey<TKey>
        where TState : struct, IBattleElement<T, TState>
    {
        private enum Op : byte
        {
            Add,
            Update,
            Remove
        }

        private readonly SortedList<TKey, TState> _values;
        private static readonly SortedList<TKey, TState> Empty = new();
        private BattleMapSnapshot(SortedList<TKey, TState> values) => _values = values;

        internal static BattleMapSnapshot<TKey, TCodec, T, TState> Capture(Dictionary<TKey, T> source, int limit)
        {
            if (source.Count > limit)
            {
                throw new InvalidOperationException("Battle dictionary exceeds its declared limit.");
            }
            if (source.Count == 0)
            {
                return new BattleMapSnapshot<TKey, TCodec, T, TState>(Empty);
            }
            var values = new SortedList<TKey, TState>(source.Count);
            foreach (var entry in source)
            {
                var element = new TState();
                element.Capture(entry.Value);
                values.Add(entry.Key, element);
            }
            return new BattleMapSnapshot<TKey, TCodec, T, TState>(values);
        }

        internal int Count => _values?.Count ?? 0;
        internal TKey KeyAt(int index) => _values.Keys[index];
        internal T ValueAt(int index) => _values.Values[index].Restore(default);
        internal int IndexOf(TKey key) => _values?.IndexOfKey(key) ?? -1;

        internal void Restore(Dictionary<TKey, T> target)
        {
            if (_values.Count == 0)
            {
                target.Clear();
                return;
            }
            List<TKey> removed = null;
            foreach (var key in target.Keys)
            {
                if (!_values.ContainsKey(key))
                {
                    (removed ??= new List<TKey>()).Add(key);
                }
            }
            if (removed != null)
            {
                foreach (var key in removed)
                {
                    target.Remove(key);
                }
            }
            foreach (var item in _values)
            {
                target.TryGetValue(item.Key, out var before);
                target[item.Key] = item.Value.Restore(before);
            }
        }

        internal bool Same(BattleMapSnapshot<TKey, TCodec, T, TState> previous)
        {
            if (_values.Count != previous._values.Count)
            {
                return false;
            }
            for (int i = 0; i < _values.Count; ++i)
            {
                if (_values.Keys[i].CompareTo(previous._values.Keys[i]) != 0 || _values.Values[i].Compare(previous._values.Values[i]).Any)
                {
                    return false;
                }
            }
            return true;
        }

        internal void Write(ref BattleWriter writer, BattleMapSnapshot<TKey, TCodec, T, TState> previous, bool full)
        {
            if (full)
            {
                writer.WriteVarUInt32((uint)_values.Count);
                foreach (var item in _values)
                {
                    default(TCodec).Write(ref writer, item.Key);
                    item.Value.Write(ref writer, default, default, true);
                }
                return;
            }
            // 两个有序视图归并，先计数，再按同样的路径写入，不创建操作列表。
            int count = Changes(previous._values, ref writer, false);
            writer.WriteVarUInt32((uint)count);
            Changes(previous._values, ref writer, true);
        }

        private int Changes(SortedList<TKey, TState> old, ref BattleWriter writer, bool write)
        {
            int count = 0, a = 0, b = 0;
            while (a < old.Count || b < _values.Count)
            {
                int order = a == old.Count ? 1 : b == _values.Count ? -1 : old.Keys[a].CompareTo(_values.Keys[b]);
                var op = order < 0 ? Op.Remove : order > 0 ? Op.Add : Op.Update;
                var key = order < 0 ? old.Keys[a] : _values.Keys[b];
                var before = order > 0 ? default : old.Values[a++];
                var value = order < 0 ? default : _values.Values[b++];
                var mask = order == 0 ? value.Compare(before) : default;
                if (order == 0 && !mask.Any)
                {
                    continue;
                }
                ++count;
                if (write)
                {
                    writer.WriteByte((byte)op);
                    default(TCodec).Write(ref writer, key);
                    if (op != Op.Remove)
                    {
                        value.Write(ref writer, before, mask, op == Op.Add);
                    }
                }
            }
            return count;
        }

        internal static BattleMapSnapshot<TKey, TCodec, T, TState> Read(
            ref BattleReader reader, BattleMapSnapshot<TKey, TCodec, T, TState> previous, bool full, int limit)
        {
            int count = reader.ReadCount(full ? limit : limit * 2, 5);
            var values = full ? new SortedList<TKey, TState>(count) : new SortedList<TKey, TState>(previous._values);
            TKey last = default;
            for (int i = 0; i < count; ++i)
            {
                var op = full ? Op.Add : (Op)reader.ReadByte();
                var key = default(TCodec).Read(ref reader);
                bool exists = values.TryGetValue(key, out var value);
                if ((i != 0 && key.CompareTo(last) <= 0) || op > Op.Remove || exists == (op == Op.Add))
                {
                    throw new InvalidDataException("Invalid battle dictionary operation or key.");
                }
                last = key;
                if (op == Op.Remove)
                {
                    values.Remove(key);
                }
                else
                {
                    value.Read(ref reader, op == Op.Add);
                    values[key] = value;
                }
            }
            if (values.Count > limit)
            {
                throw new InvalidDataException("Battle dictionary exceeds its declared limit.");
            }
            return new BattleMapSnapshot<TKey, TCodec, T, TState>(values);
        }
    }
}
