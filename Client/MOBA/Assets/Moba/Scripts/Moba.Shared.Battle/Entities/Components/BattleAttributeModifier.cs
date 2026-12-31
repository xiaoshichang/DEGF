using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>MultiplyAdditive 传比例增量（提高 3% 传 0.03），MultiplyCompound 传完整倍率（减速 45% 传 0.55）。</summary>
    public enum BattleModifierOp
    {
        AddBase,
        MultiplyAdditive,
        MultiplyCompound,
        StrongestAdditive
    }

    public readonly struct BattleAttributeModifier
    {
        public BattleAttributeId Attribute { get; }
        public BattleModifierOp Operation { get; }
        public FixedPoint Magnitude { get; }
        /// <summary>仅在所属 Buff 实例内用于更新。匿名修正没有键。</summary>
        public string Key { get; }

        public BattleAttributeModifier(BattleAttributeId attribute, BattleModifierOp operation, FixedPoint magnitude, string key = null)
        {
            Attribute = attribute;
            Operation = operation;
            Magnitude = magnitude;
            Key = key;
        }
    }

    /// <summary>标识一个属性组件上的一组修正。是否仍在生效由该组件的 HasModifiers 判断。</summary>
    public readonly struct BattleModifierHandle : IEquatable<BattleModifierHandle>
    {
        private readonly object _scope;
        public ulong Value { get; }
        public bool IsValid => Value != 0;

        internal BattleModifierHandle(object scope, ulong value)
        {
            _scope = scope;
            Value = value;
        }

        public bool Equals(BattleModifierHandle other) => _scope == other._scope && Value == other.Value;
        public override bool Equals(object obj) => obj is BattleModifierHandle other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
        public static bool operator ==(BattleModifierHandle left, BattleModifierHandle right) => left.Equals(right);
        public static bool operator !=(BattleModifierHandle left, BattleModifierHandle right) => !left.Equals(right);
    }

    /// <summary>按运算聚合单个属性的修正，在本次提交内完成计算。</summary>
    internal sealed class BattleAttributeAggregator
    {
        private FixedPoint _addBase;
        private FixedPoint _strongestAdditive;
        private FixedPoint _multiplyAdditive = FixedPoint.One;
        private FixedPoint _multiplyCompound = FixedPoint.One;

        internal void Add(in BattleAttributeModifier modifier)
        {
            switch (modifier.Operation)
            {
                case BattleModifierOp.AddBase:
                    _addBase += modifier.Magnitude;
                    break;
                case BattleModifierOp.MultiplyAdditive:
                    _multiplyAdditive += modifier.Magnitude;
                    break;
                case BattleModifierOp.StrongestAdditive:
                    if (modifier.Magnitude > _strongestAdditive) _strongestAdditive = modifier.Magnitude;
                    break;
                case BattleModifierOp.MultiplyCompound:
                    _multiplyCompound = BattleEntityAttributeComponent.UseStrongest(modifier.Attribute)
                        ? FixedMath.Min(_multiplyCompound, modifier.Magnitude)
                        : _multiplyCompound * modifier.Magnitude;
                    break;
            }
        }

        internal FixedPoint Evaluate(FixedPoint baseValue)
        {
            if (_multiplyAdditive <= 0)
            {
                throw new ArgumentException($"Invalid combined multiplier {_multiplyAdditive}.");
            }
            return (baseValue + _addBase) * (_multiplyAdditive + _strongestAdditive) * _multiplyCompound;
        }
    }
}
