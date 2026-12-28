using System;
using System.IO;

namespace Moba.Battle
{
    /// <summary>只保存显式加入的标签，按词典顺序排列。default 表示空集合。</summary>
    public readonly struct BattleTagContainer
    {
        private readonly BattleTag[] _tags;
        public int Count => _tags?.Length ?? 0;
        public bool IsEmpty => Count == 0;
        public BattleTag this[int index] => (_tags ?? Array.Empty<BattleTag>())[index];

        public BattleTagContainer(params BattleTag[] tags)
        {
            _tags = (BattleTag[])tags.Clone();
            ValidateAndSort(_tags);
        }

        private static void ValidateAndSort(BattleTag[] tags)
        {
            Array.Sort(tags, (a, b) => a.Id.CompareTo(b.Id));
            for (int i = 0; i < tags.Length; i++)
            {
                if (!tags[i].IsValid)
                {
                    throw new InvalidDataException("不能添加无效标签。");
                }
                if (i > 0 && tags[i] == tags[i - 1])
                {
                    throw new InvalidDataException($"重复标签 '{tags[i]}'。");
                }
            }
        }

        public static BattleTagContainer Parse(string[] names, BattleTag root) =>
            names == null || names.Length == 0 ? default : new BattleTagContainer(names, root);

        private BattleTagContainer(string[] names, BattleTag root)
        {
            _tags = new BattleTag[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                var tag = BattleTagRegistry.Get(names[i]);
                if (!tag.Matches(root))
                {
                    throw new InvalidDataException($"标签 '{tag}' 不属于 {root}。");
                }
                _tags[i] = tag;
            }
            ValidateAndSort(_tags);
        }

        public bool HasTag(BattleTag tag)
        {
            for (int i = 0; i < Count; i++)
            {
                if (_tags[i].Matches(tag))
                {
                    return true;
                }
            }
            return false;
        }

        public bool HasTagExact(BattleTag tag)
        {
            for (int i = 0; i < Count; i++)
            {
                if (_tags[i] == tag)
                {
                    return true;
                }
            }
            return false;
        }

        public bool HasAny(in BattleTagContainer tags) => Check(tags, false, false);
        public bool HasAll(in BattleTagContainer tags) => Check(tags, true, false);
        public bool HasAnyExact(in BattleTagContainer tags) => Check(tags, false, true);
        public bool HasAllExact(in BattleTagContainer tags) => Check(tags, true, true);

        private bool Check(in BattleTagContainer tags, bool all, bool exact)
        {
            for (int i = 0; i < tags.Count; i++)
            {
                bool found = exact ? HasTagExact(tags[i]) : HasTag(tags[i]);
                if (all && !found)
                {
                    return false;
                }
                if (!all && found)
                {
                    return true;
                }
            }
            return all;
        }
    }
}
