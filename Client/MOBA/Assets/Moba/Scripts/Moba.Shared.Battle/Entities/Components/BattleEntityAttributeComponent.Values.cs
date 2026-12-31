using System;
using System.Collections.Generic;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>仅用于战斗逻辑。网络位号由生成器独立分配。</summary>
    public enum BattleAttributeId
    {
        MaxHealth = 1,
        MaxMana,
        AttackDamage,
        AbilityPower,
        Armor,
        MagicResist,
        MoveSpeed,
        AttackRange,
        AttackIntervalSeconds,
        AttackWindupSeconds,
        CollisionRadius,
        AttackSpeedBonus,
        Tenacity,
        HealingReceivedMultiplier,
        Health,
        Mana
    }

    /// <summary>基础值包含已结算的即时变化，当前值还包含生效中的修正。</summary>
    public sealed partial class BattleAttributeData<T> where T : struct, IEquatable<T>
    {
        public BattleAttributeId Id { get; }
        public T BaseValue { get; private set; }

        [BattleProperty]
        public T CurrentValue { get; private set; }
        public event Action<T, T> Changed;

        internal BattleAttributeData(BattleAttributeId id, T value)
        {
            Id = id;
            BaseValue = CurrentValue = value;
        }

        // 生命和法力只接受即时结算，没有可撤销的修正。
        internal void SetResourceValue(T value) => BaseValue = CurrentValue = value;

        internal bool SetCurrentValue(T value)
        {
            bool changed = !CurrentValue.Equals(value);
            CurrentValue = value;
            return changed;
        }

        internal void Publish(T previous)
        {
            if (!previous.Equals(CurrentValue))
            {
                Changed?.Invoke(previous, CurrentValue);
            }
        }
    }

    /// <summary>属性值、数值约束与提交后的联动。</summary>
    public sealed partial class BattleEntityAttributeComponent
    {
        private readonly BattleEntityAttributeValues _basis;
        private readonly BattleEntityMovementComponent _movement;

        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAttributeData<int> Health { get; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAttributeData<int> MaxHealth { get; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAttributeData<int> Mana { get; }
        [BattleProperty(BattlePropertyFlag.Initial)]
        public BattleAttributeData<int> MaxMana { get; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAttributeData<int> AttackDamage { get; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAttributeData<int> AbilityPower { get; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAttributeData<int> Armor { get; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAttributeData<int> MagicResist { get; }
        public BattleAttributeData<FixedPoint> MoveSpeed { get; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAttributeData<FixedPoint> AttackRange { get; }
        public BattleAttributeData<FixedPoint> AttackIntervalSeconds { get; }
        [BattleProperty(BattlePropertyFlag.Initial)]
        public BattleAttributeData<FixedPoint> AttackWindupSeconds { get; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAttributeData<FixedPoint> CollisionRadius { get; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAttributeData<FixedPoint> AttackSpeedBonus { get; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAttributeData<FixedPoint> Tenacity { get; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAttributeData<FixedPoint> HealingReceivedMultiplier { get; }

        internal BattleEntityAttributeComponent(in BattleEntityAttributeValues basis,
            BattleEntityMovementComponent movement, BattleEntityResourceComponent resources)
        {
            _resources = resources;
            _basis = basis;
            _movement = movement;
            Health = new(BattleAttributeId.Health, basis.Health);
            MaxHealth = new(BattleAttributeId.MaxHealth, basis.MaxHealth);
            Mana = new(BattleAttributeId.Mana, basis.Mana);
            MaxMana = new(BattleAttributeId.MaxMana, basis.MaxMana);
            AttackDamage = new(BattleAttributeId.AttackDamage, basis.AttackDamage);
            AbilityPower = new(BattleAttributeId.AbilityPower, basis.AbilityPower);
            Armor = new(BattleAttributeId.Armor, basis.Armor);
            MagicResist = new(BattleAttributeId.MagicResist, basis.MagicResist);
            MoveSpeed = new(BattleAttributeId.MoveSpeed, basis.MoveSpeed);
            AttackRange = new(BattleAttributeId.AttackRange, basis.AttackRange);
            AttackIntervalSeconds = new(BattleAttributeId.AttackIntervalSeconds, basis.AttackIntervalSeconds);
            AttackWindupSeconds = new(BattleAttributeId.AttackWindupSeconds, basis.AttackWindupSeconds);
            CollisionRadius = new(BattleAttributeId.CollisionRadius, basis.CollisionRadius);
            AttackSpeedBonus = new(BattleAttributeId.AttackSpeedBonus, basis.AttackSpeedBonus);
            Tenacity = new(BattleAttributeId.Tenacity, basis.Tenacity);
            HealingReceivedMultiplier = new(BattleAttributeId.HealingReceivedMultiplier, basis.HealingReceivedMultiplier);
        }

        internal BattleEntityAttributeValues Basis => _basis;

        // 仅用于权威业务批量提交，快照传输由生成器按声明处理。
        private BattleEntityAttributeValues CaptureValues()
        {
            var values = _basis;
            values.Capture(this);
            values.MoveSpeed = MoveSpeed.CurrentValue;
            values.AttackIntervalSeconds = AttackIntervalSeconds.CurrentValue;
            return values;
        }

        internal void RestoreDerived(in BattleEntityAttributeValues values)
        {
            Health.SetResourceValue(values.Health);
            Mana.SetResourceValue(values.Mana);
            MoveSpeed.SetCurrentValue(values.MoveSpeed);
            AttackIntervalSeconds.SetCurrentValue(values.AttackIntervalSeconds);
        }

        private bool CommitChanges(in BattleEntityAttributeValues previous, in BattleEntityAttributeValues next)
        {
            if (!SetCurrentValues(next))
            {
                return false;
            }
            PostAttributeChange(previous);
            return true;
        }

        private bool SetCurrentValues(in BattleEntityAttributeValues state)
        {
            bool changed = MaxHealth.SetCurrentValue(state.MaxHealth);
            changed |= AttackDamage.SetCurrentValue(state.AttackDamage);
            changed |= AbilityPower.SetCurrentValue(state.AbilityPower);
            changed |= Armor.SetCurrentValue(state.Armor);
            changed |= MagicResist.SetCurrentValue(state.MagicResist);
            changed |= MoveSpeed.SetCurrentValue(state.MoveSpeed);
            changed |= CollisionRadius.SetCurrentValue(state.CollisionRadius);
            changed |= AttackRange.SetCurrentValue(state.AttackRange);
            changed |= AttackIntervalSeconds.SetCurrentValue(state.AttackIntervalSeconds);
            changed |= AttackSpeedBonus.SetCurrentValue(state.AttackSpeedBonus);
            changed |= Tenacity.SetCurrentValue(state.Tenacity);
            changed |= HealingReceivedMultiplier.SetCurrentValue(state.HealingReceivedMultiplier);
            return changed;
        }

        private void PublishChanges(in BattleEntityAttributeValues previous)
        {
            MaxHealth.Publish(previous.MaxHealth);
            AttackDamage.Publish(previous.AttackDamage);
            AbilityPower.Publish(previous.AbilityPower);
            Armor.Publish(previous.Armor);
            MagicResist.Publish(previous.MagicResist);
            MoveSpeed.Publish(previous.MoveSpeed);
            CollisionRadius.Publish(previous.CollisionRadius);
            AttackRange.Publish(previous.AttackRange);
            AttackIntervalSeconds.Publish(previous.AttackIntervalSeconds);
            AttackSpeedBonus.Publish(previous.AttackSpeedBonus);
            Tenacity.Publish(previous.Tenacity);
            HealingReceivedMultiplier.Publish(previous.HealingReceivedMultiplier);
        }

        // 减速与重伤分别取最低的剩余倍率。
        internal static bool UseStrongest(BattleAttributeId attribute) =>
            attribute is BattleAttributeId.MoveSpeed or BattleAttributeId.HealingReceivedMultiplier;

        // 所有支持的组合都允许数值 0，技能图加载时可先校验属性和运算，执行时再检查表达式结果。
        internal static bool IsValidModifier(BattleAttributeId attribute, BattleModifierOp op, FixedPoint value = default)
        {
            return attribute switch
            {
                BattleAttributeId.MaxHealth or BattleAttributeId.CollisionRadius when op == BattleModifierOp.MultiplyAdditive => value > -1 && value.Raw <= int.MaxValue,
                BattleAttributeId.MaxHealth or BattleAttributeId.AttackDamage or BattleAttributeId.AbilityPower
                    or BattleAttributeId.Armor or BattleAttributeId.MagicResist =>
                    op == BattleModifierOp.AddBase && value.Raw % FixedPoint.Scale == 0 && value >= int.MinValue && value <= int.MaxValue,
                BattleAttributeId.MoveSpeed when op is BattleModifierOp.MultiplyAdditive or BattleModifierOp.StrongestAdditive => value >= 0 && value.Raw <= int.MaxValue,
                BattleAttributeId.MoveSpeed or BattleAttributeId.HealingReceivedMultiplier =>
                    op == BattleModifierOp.MultiplyCompound && value >= 0 && value <= 1,
                BattleAttributeId.AttackRange => op == BattleModifierOp.AddBase && value.Raw is >= int.MinValue and <= int.MaxValue,
                BattleAttributeId.AttackSpeedBonus => op == BattleModifierOp.AddBase && value > -1 && value.Raw <= int.MaxValue,
                BattleAttributeId.Tenacity => op == BattleModifierOp.AddBase && value >= 0 && value <= 1,
                _ => false
            };
        }

        /// <summary>提交前只处理数值，不执行外部回调。攻速与普攻间隔在同一份候选值上更新。</summary>
        private BattleEntityAttributeValues PreAttributeChange(Dictionary<BattleAttributeId, BattleAttributeAggregator> affected,
            BattleEntityAttributeValues next)
        {
            foreach (var pair in affected)
            {
                var aggregator = pair.Value;
                switch (pair.Key)
                {
                    case BattleAttributeId.MaxHealth:
                        next.MaxHealth = aggregator.Evaluate(MaxHealth.BaseValue).ToInt();
                        if (next.MaxHealth <= 0)
                        {
                            throw new ArgumentException($"Invalid MaxHealth {next.MaxHealth}.");
                        }
                        break;
                    case BattleAttributeId.AttackDamage:
                        next.AttackDamage = aggregator.Evaluate(AttackDamage.BaseValue).ToInt();
                        if (next.AttackDamage < 0)
                        {
                            throw new ArgumentException($"Invalid AttackDamage {next.AttackDamage}.");
                        }
                        break;
                    case BattleAttributeId.AbilityPower:
                        next.AbilityPower = aggregator.Evaluate(AbilityPower.BaseValue).ToInt();
                        if (next.AbilityPower < 0)
                        {
                            throw new ArgumentException($"Invalid AbilityPower {next.AbilityPower}.");
                        }
                        break;
                    case BattleAttributeId.Armor:
                        next.Armor = Math.Max(0, aggregator.Evaluate(Armor.BaseValue).ToInt());
                        break;
                    case BattleAttributeId.MagicResist:
                        next.MagicResist = Math.Max(0, aggregator.Evaluate(MagicResist.BaseValue).ToInt());
                        break;
                    case BattleAttributeId.MoveSpeed:
                        next.MoveSpeed = aggregator.Evaluate(MoveSpeed.BaseValue);
                        if (next.MoveSpeed.Raw > int.MaxValue)
                        {
                            throw new ArgumentException($"MoveSpeed {next.MoveSpeed} exceeds snapshot precision.");
                        }
                        break;
                    case BattleAttributeId.CollisionRadius:
                        next.CollisionRadius = aggregator.Evaluate(CollisionRadius.BaseValue);
                        if (next.CollisionRadius <= 0 || next.CollisionRadius.Raw > int.MaxValue)
                        {
                            throw new ArgumentException($"Invalid CollisionRadius {next.CollisionRadius}.");
                        }
                        break;
                    case BattleAttributeId.AttackRange:
                        next.AttackRange = aggregator.Evaluate(AttackRange.BaseValue);
                        if (next.AttackRange <= 0 || next.AttackRange.Raw > int.MaxValue)
                        {
                            throw new ArgumentException($"Invalid AttackRange {next.AttackRange}.");
                        }
                        break;
                    case BattleAttributeId.AttackSpeedBonus:
                        next.AttackSpeedBonus = aggregator.Evaluate(AttackSpeedBonus.BaseValue);
                        if (!next.TryUpdateAttackInterval(_basis))
                        {
                            throw new ArgumentException($"Invalid AttackSpeedBonus {next.AttackSpeedBonus}.");
                        }
                        break;
                    case BattleAttributeId.Tenacity:
                        next.Tenacity = aggregator.Evaluate(Tenacity.BaseValue);
                        if (next.Tenacity > 1)
                        {
                            throw new ArgumentException($"Invalid Tenacity {next.Tenacity}.");
                        }
                        break;
                    case BattleAttributeId.HealingReceivedMultiplier:
                        next.HealingReceivedMultiplier = aggregator.Evaluate(HealingReceivedMultiplier.BaseValue);
                        break;
                }
            }
            return next;
        }

        private void PostAttributeChange(in BattleEntityAttributeValues previous)
        {
            // 上限收缩时先裁减，整批提交后再通知。上限增加不自动治疗。
            if (Health.CurrentValue > MaxHealth.CurrentValue)
            {
                Health.SetResourceValue(MaxHealth.CurrentValue);
            }
            if (CollisionRadius.CurrentValue != previous.CollisionRadius)
            {
                Owner.GetComponent<BattleEntityCollisionComponent>().SetRadius(CollisionRadius.CurrentValue);
            }
            if (MoveSpeed.CurrentValue != previous.MoveSpeed)
            {
                _movement.SetSpeed(MoveSpeed.CurrentValue);
            }
        }
    }
}
