using System;
using System.Collections.Generic;

namespace Moba.Battle
{
    /// <summary>管理属性修正与即时写入，统一提交和发布变化通知。</summary>
    public sealed partial class BattleEntityAttributeComponent : BattleEntityComponent
    {
        private readonly BattleEntityResourceComponent _resources;
        // 句柄只保留作用域标记，避免长期持有整个英雄和对局。
        private readonly object _modifierScope = new();
        private ulong _lastModifierId;
        private Dictionary<BattleModifierHandle, BattleAttributeModifier[]> _modifiers = new();
        private bool _notifying;

        internal ulong LastModifierId => _lastModifierId;

        /// <summary>实体销毁后，已发出的句柄全部失效。</summary>
        protected override void OnUnInit() => _modifiers.Clear();

        // 调试查询只读出值副本，不暴露可变数组。
        public IEnumerable<(BattleModifierHandle Handle, BattleAttributeModifier Modifier)> EnumerateModifiers()
        {
            foreach (var pair in _modifiers)
            {
                foreach (var modifier in pair.Value)
                {
                    yield return (pair.Key, modifier);
                }
            }
        }

        /// <summary>一起生效和撤销的修正共用一个句柄。</summary>
        public BattleModifierHandle AddModifiers(params BattleAttributeModifier[] modifiers) =>
            ApplyBatch((ModifierChange.Add, default, modifiers))[0];

        /// <summary>整组替换，保留原句柄。</summary>
        public void UpdateModifiers(BattleModifierHandle handle, params BattleAttributeModifier[] modifiers) =>
            ApplyBatch((ModifierChange.Update, handle, modifiers));

        public void RemoveModifiers(BattleModifierHandle handle) => ApplyBatch((ModifierChange.Remove, handle, null));

        public bool HasModifiers(BattleModifierHandle handle) => _modifiers.ContainsKey(handle);

        internal enum ModifierChange { Add, Update, Remove }

        // 多组修正先在副本上计算，整批通过才提交编号和属性，按请求顺序返回对应句柄。
        internal BattleModifierHandle[] ApplyBatch(
            params (ModifierChange Kind, BattleModifierHandle Handle, BattleAttributeModifier[] Modifiers)[] changes)
        {
            EnsureWritable();
            if (changes == null || changes.Length == 0)
            {
                throw new ArgumentException("An attribute batch requires at least one change.", nameof(changes));
            }

            var groups = new Dictionary<BattleModifierHandle, BattleAttributeModifier[]>(_modifiers);
            var affected = new Dictionary<BattleAttributeId, BattleAttributeAggregator>();
            var handles = new BattleModifierHandle[changes.Length];
            ulong lastId = _lastModifierId;
            for (int index = 0; index < changes.Length; ++index)
            {
                var (kind, handle, modifiers) = changes[index];
                if (kind == ModifierChange.Add)
                {
                    handle = new BattleModifierHandle(_modifierScope, checked(++lastId));
                }
                else
                {
                    if (!_modifiers.TryGetValue(handle, out var old) || Array.IndexOf(handles, handle, 0, index) >= 0)
                    {
                        throw new ArgumentException($"Unknown or repeated modifier handle {handle.Value}.");
                    }
                    // 更新时同时收集新旧属性，避免漏掉被删除的条目。
                    foreach (var modifier in old)
                    {
                        Include(affected, modifier.Attribute);
                    }
                }
                handles[index] = handle;
                if (kind == ModifierChange.Remove)
                {
                    groups.Remove(handle);
                    continue;
                }
                if (modifiers == null || modifiers.Length == 0)
                {
                    throw new ArgumentException("Adding or updating requires at least one modifier.", nameof(changes));
                }
                var entries = (BattleAttributeModifier[])modifiers.Clone();
                for (int i = 0; i < entries.Length; ++i)
                {
                    var entry = entries[i];
                    if (!IsValidModifier(entry.Attribute, entry.Operation, entry.Magnitude))
                    {
                        throw new ArgumentException($"Invalid modifier on handle {handle.Value}: {entry.Attribute} {entry.Operation} {entry.Magnitude}.");
                    }
                    for (int j = 0; j < i; ++j)
                    {
                        var other = entries[j];
                        if (entry.Attribute == other.Attribute && entry.Operation == other.Operation)
                        {
                            throw new ArgumentException($"Duplicate {entry.Attribute} {entry.Operation} on handle {handle.Value}.");
                        }
                    }
                    Include(affected, entry.Attribute);
                }
                groups[handle] = entries;
            }

            foreach (var entries in groups.Values)
            {
                foreach (var modifier in entries)
                {
                    if (affected.TryGetValue(modifier.Attribute, out var aggregator))
                    {
                        aggregator.Add(modifier);
                    }
                }
            }

            // 即使最终值相同也要提交句柄和修正。
            var previous = CaptureValues();
            var next = PreAttributeChange(affected, previous);
            _lastModifierId = lastId;
            _modifiers = groups;
            if (!CommitChanges(previous, next))
            {
                return handles;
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
            return handles;
        }

        private static void Include(Dictionary<BattleAttributeId, BattleAttributeAggregator> affected, BattleAttributeId id)
        {
            if (!affected.ContainsKey(id))
            {
                affected.Add(id, new BattleAttributeAggregator());
            }
        }

        /// <summary>资源组件已结算实际变化量。即时更新基础值和当前值，沿用属性通知与重入保护。</summary>
        internal void ApplyResourceChange(BattleAttributeData<int> attribute, int delta, BattleResourceChangeReason reason,
            BattleEventType? feedback, BattleEffectContext context = default, BattleDamageResult damage = null)
        {
            EnsureWritable();
            if (delta == 0)
            {
                return;
            }
            // 业务入口选择反馈类型。先通过写入权限和容量检查，再修改资源并通知监听者。
            if (attribute == Health && delta == -Health.CurrentValue)
            {
                Owner.GetComponent<BattleEntityLifeComponent>().MarkLethal(context, damage);
            }
            if (feedback.HasValue)
            {
                Owner.Battle.Events.Add(new BattleEvent(feedback.Value, Owner.Id, Math.Abs(delta), context.Instigator));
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
            if (_notifying || Owner?.SimulationMode != BattleEntitySimulationMode.Authority)
            {
                throw new InvalidOperationException("Cannot modify attributes during notification or outside an active authority.");
            }
        }
    }
}
