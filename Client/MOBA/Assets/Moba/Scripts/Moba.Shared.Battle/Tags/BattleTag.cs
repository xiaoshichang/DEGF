using System;
using System.Collections.Generic;
using System.IO;

namespace Moba.Battle
{
    /// <summary>ID 仅在当前编译词典内有效。配置与持久化使用完整路径。</summary>
    public readonly struct BattleTag : IEquatable<BattleTag>
    {
        public ushort Id { get; }
        public bool IsValid => Id != 0;
        public string Name => BattleTagRegistry.Table[Id].Name;
        public string DisplayName => BattleTagRegistry.Table[Id].DisplayName;
        public string Description => BattleTagRegistry.Table[Id].Description;
        public BattleTag Parent => new(BattleTagRegistry.Table[Id].Parent);

        internal BattleTag(ushort id) => Id = id;

        public bool Matches(BattleTag query) =>
            query.IsValid && Id >= query.Id && Id <= BattleTagRegistry.Table[query.Id].Last;

        public bool Equals(BattleTag other) => Id == other.Id;
        public override bool Equals(object obj) => obj is BattleTag tag && Equals(tag);
        public override int GetHashCode() => Id;
        public override string ToString() => Name ?? string.Empty;
        public static bool operator ==(BattleTag left, BattleTag right) => left.Equals(right);
        public static bool operator !=(BattleTag left, BattleTag right) => !left.Equals(right);
    }

    public static partial class BattleTagRegistry
    {
        internal readonly struct Info
        {
            internal readonly string Name, DisplayName, Description;
            internal readonly ushort Parent, Last;

            internal Info(string name, string displayName, string description, ushort parent, ushort last)
            {
                Name = name;
                DisplayName = displayName;
                Description = description;
                Parent = parent;
                Last = last;
            }
        }

        internal static readonly Info[] Table = CreateTable();
        private static readonly Dictionary<string, BattleTag> ByName = new(StringComparer.Ordinal);
        public static int Count => Table.Length - 1;
        public static IEnumerable<BattleTag> All
        {
            get
            {
                for (int i = 1; i < Table.Length; i++)
                {
                    yield return new BattleTag((ushort)i);
                }
            }
        }

        static BattleTagRegistry()
        {
            foreach (var tag in All)
            {
                ByName.Add(tag.Name, tag);
            }
        }

        public static bool TryGet(string name, out BattleTag tag)
        {
            tag = default;
            return name != null && ByName.TryGetValue(name, out tag);
        }

        public static BattleTag Get(string name) => TryGet(name, out var tag) ? tag
            : throw new InvalidDataException($"未注册的战斗标签 '{name}'。");
    }
}
