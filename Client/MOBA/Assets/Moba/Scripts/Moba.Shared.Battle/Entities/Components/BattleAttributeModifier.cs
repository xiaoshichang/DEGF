using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>MultiplyAdditive 传比例增量（提高 3% 传 0.03），MultiplyCompound 传完整倍率（减速 45% 传 0.55）。</summary>
    public enum BattleModifierOp
    {
        AddBase,
        MultiplyAdditive,
        MultiplyCompound
    }

    public readonly struct BattleAttributeModifier
    {
        public BattleAttributeId Attribute { get; }
        public BattleModifierOp Operation { get; }
        public FixedPoint Magnitude { get; }

        public BattleAttributeModifier(BattleAttributeId attribute, BattleModifierOp operation, FixedPoint magnitude)
        {
            Attribute = attribute;
            Operation = operation;
            Magnitude = magnitude;
        }
    }

    /// <summary>同一目标内按来源实例号整份替换，空集合撤销来源。</summary>
    public readonly struct BattleAttributeChange
    {
        internal ulong SourceId { get; }
        internal BattleAttributeModifier[] Modifiers { get; }

        public BattleAttributeChange(ulong sourceId, params BattleAttributeModifier[] modifiers)
        {
            SourceId = sourceId;
            Modifiers = modifiers;
        }
    }

    /// <summary>按运算聚合单个属性的修正，在本次提交内完成计算。</summary>
    internal sealed class BattleAttributeAggregator
    {
        private FixedPoint _addBase;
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
                case BattleModifierOp.MultiplyCompound:
                    _multiplyCompound = BattleAttributeComponent.UseStrongest(modifier.Attribute)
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
            return (baseValue + _addBase) * _multiplyAdditive * _multiplyCompound;
        }
    }
}
