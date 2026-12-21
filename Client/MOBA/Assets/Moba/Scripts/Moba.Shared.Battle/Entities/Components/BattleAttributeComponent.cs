using System;
using System.Collections.Generic;

namespace Moba.Battle
{
    /// <summary>管理属性修正与即时写入，统一提交和发布变化通知。</summary>
    public sealed class BattleAttributeComponent : BattleComponent
    {
        private readonly BattleResourceComponent _resources;
        private Dictionary<ulong, BattleAttributeModifier[]> _sources = new();
        private bool _notifying;

        public BattleAttributeSet Set { get; }
        internal ulong ChangedFrameID { get; private set; }

        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAttributeValues State => Set.Capture();

        internal BattleAttributeComponent(in BattleAttributeValues basis, BattleMovementComponent movement, BattleResourceComponent resources)
        {
            _resources = resources;
            Set = new BattleAttributeSet(basis, movement);
        }

        /// <summary>代理和预测只还原权威结果，保留每个属性对象及其监听者。</summary>
        internal void RestoreState(in BattleAttributeValues state)
        {
            Set.RestoreState(state);
        }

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
                    BattleAttributeSet.ValidateModifier(id, entry);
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
            var previous = State;
            var next = Set.PreAttributeChange(affected, previous);
            _sources = sources;
            if (!Set.CommitChanges(previous, next))
            {
                return;
            }

            BeginNotification();
            try
            {
                Set.PublishChanges(previous);
                if (previous.Health != Set.Health.CurrentValue)
                {
                    PublishResourceChange(Set.Health, previous.Health, BattleResourceChangeReason.MaxHealthReduced);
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

        /// <summary>资源组件已结算实际变化量。即时更新基础值和当前值，沿用属性同步与重入保护。</summary>
        internal void ApplyResourceChange(BattleAttributeData<int> attribute, int delta, BattleResourceChangeReason reason)
        {
            EnsureWritable();
            if (delta == 0)
            {
                return;
            }
            int previous = attribute.CurrentValue;
            attribute.SetResourceValue(previous + delta);
            BeginNotification();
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

        private void BeginNotification()
        {
            // 驱动先提交指令，再推进系统。CurrentFrameID 在所有系统结束后才递增。
            Owner.ChangedFrameID = ChangedFrameID = Owner.Battle.CurrentFrameID + 1;
            _notifying = true;
        }
    }
}
