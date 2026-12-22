using System;
using System.Collections.Generic;

namespace Moba.Battle
{
    /// <summary>管理属性修正与即时写入，统一提交和发布变化通知。</summary>
    public sealed partial class BattleAttributeComponent : BattleComponent
    {
        private readonly BattleResourceComponent _resources;
        private Dictionary<ulong, BattleAttributeModifier[]> _sources = new();
        private bool _notifying;

#if DE_SERVER && DEBUG
        // 调试查询只读出值副本，不暴露来源字典和可变数组。
        public IEnumerable<(ulong SourceId, BattleAttributeModifier Modifier)> EnumerateModifiers()
        {
            foreach (var pair in _sources)
                foreach (var modifier in pair.Value)
                    yield return (pair.Key, modifier);
        }
#endif

        public void ReplaceSource(ulong sourceId, params BattleAttributeModifier[] modifiers)
        {
            if (modifiers == null || modifiers.Length == 0)
            {
                throw new ArgumentException("A replacement requires at least one modifier.", nameof(modifiers));
            }
            ApplyBatch(new BattleAttributeChange(sourceId, modifiers));
        }

        public void RemoveSource(ulong sourceId) => ApplyBatch(new BattleAttributeChange(sourceId));

        public void ApplyBatch(params BattleAttributeChange[] changes)
        {
            EnsureWritable();
            if (changes == null || changes.Length == 0)
            {
                throw new ArgumentException("An attribute batch requires at least one source.", nameof(changes));
            }

            var sources = new Dictionary<ulong, BattleAttributeModifier[]>(_sources);
            var affected = new Dictionary<BattleAttributeId, BattleAttributeAggregator>();
            var ids = new HashSet<ulong>();
            foreach (var change in changes)
            {
                ulong id = change.SourceId;
                if (id == 0 || change.Modifiers == null || !ids.Add(id))
                {
                    throw new ArgumentException($"Invalid or repeated attribute source {id}.");
                }
                // 替换时同时收集新旧属性，避免漏掉被删除的条目。
                if (sources.TryGetValue(id, out var old))
                {
                    foreach (var modifier in old)
                    {
                        Include(affected, modifier.Attribute);
                    }
                }
                if (change.Modifiers.Length == 0)
                {
                    if (!sources.Remove(id))
                    {
                        throw new ArgumentException($"Unknown attribute source {id}.");
                    }
                    continue;
                }
                var entries = (BattleAttributeModifier[])change.Modifiers.Clone();
                for (int i = 0; i < entries.Length; ++i)
                {
                    var entry = entries[i];
                    ValidateModifier(id, entry);
                    for (int j = 0; j < i; ++j)
                    {
                        var other = entries[j];
                        if (entry.Attribute == other.Attribute && entry.Operation == other.Operation)
                        {
                            throw new ArgumentException($"Duplicate {entry.Attribute} {entry.Operation} on source {id}.");
                        }
                    }
                    Include(affected, entry.Attribute);
                }
                sources[id] = entries;
            }

            foreach (var entries in sources.Values)
            {
                foreach (var modifier in entries)
                {
                    if (affected.TryGetValue(modifier.Attribute, out var aggregator))
                    {
                        aggregator.Add(modifier);
                    }
                }
            }

            // 先校验整批结果。即使最终值相同也要提交新的来源集合。
            var previous = CaptureValues();
            var next = PreAttributeChange(affected, previous);
            _sources = sources;
            if (!CommitChanges(previous, next))
            {
                return;
            }

            _notifying = true;
            try
            {
                PublishChanges(previous);
                if (previous.Health != Health.CurrentValue)
                {
                    PublishResourceChange(Health, previous.Health, BattleResourceChangeReason.MaxHealthReduced);
                }
            }
            finally
            {
                _notifying = false;
            }
        }

        private static void Include(Dictionary<BattleAttributeId, BattleAttributeAggregator> affected, BattleAttributeId id)
        {
            if (!affected.ContainsKey(id))
            {
                affected.Add(id, new BattleAttributeAggregator());
            }
        }

        /// <summary>资源组件已结算实际变化量。即时更新基础值和当前值，沿用属性通知与重入保护。</summary>
        internal void ApplyResourceChange(BattleAttributeData<int> attribute, int delta, BattleResourceChangeReason reason)
        {
            EnsureWritable();
            if (delta == 0)
            {
                return;
            }
            int previous = attribute.CurrentValue;
            attribute.SetResourceValue(previous + delta);
            _notifying = true;
            try
            {
                PublishResourceChange(attribute, previous, reason);
            }
            finally
            {
                _notifying = false;
            }
        }

        private void PublishResourceChange(BattleAttributeData<int> attribute, int previous, BattleResourceChangeReason reason)
        {
            attribute.Publish(previous);
            _resources.PublishChange(attribute, previous, reason);
        }

        private void EnsureWritable()
        {
            if (_notifying || Owner.SimulationMode != BattleEntitySimulationMode.Authority)
            {
                throw new InvalidOperationException($"Cannot modify attributes of entity {Owner.Id.Value} during notification or outside authority.");
            }
        }
    }
}
