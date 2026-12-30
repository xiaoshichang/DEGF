using System;
using System.Collections.Generic;
using System.IO;
using FixedNumerics;

namespace Moba.Battle
{
    public enum SpawnAttribute { AttackDamage, MaxHealth, Armor, MagicResist, AbilityPower }

    internal sealed class SpawnUnitNode : GraphNode<AbilityContext>
    {
        private readonly Func<GraphContext, GraphValue> _position;
        private readonly List<(SpawnAttribute Attribute, GraphExpression Expression)> _overrides = new();

        internal SpawnUnitNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Scope != GraphScope.WindupEnd || data.Duration <= 0 || data.SummonId <= 0 ||
                data.MaxCount is < 1 or > BattleSummonSystem.Capacity)
            {
                throw new InvalidDataException("SpawnUnit 需要前摇结束入口、召唤物、正持续时间和有效数量上限。");
            }
            _position = slots.Read(data.Position, AbilityVariableType.Vector);
            foreach (var item in data.AttributeOverrides)
            {
                if (!Enum.TryParse<SpawnAttribute>(item.Name, out var key) || key.ToString() != item.Name ||
                    !Enum.IsDefined(typeof(SpawnAttribute), key) || _overrides.Exists(pair => pair.Attribute == key) ||
                    string.IsNullOrWhiteSpace(item.Value))
                {
                    throw new InvalidDataException($"无效或重复的召唤属性 {item.Name}。");
                }
                _overrides.Add((key, new GraphExpression(item.Value, slots)));
            }
        }

        protected override bool Execute(AbilityContext context)
        {
            var owner = (BattleHero)context.Caster;
            var definition = owner.Definition.Summons[Data.SummonId];
            var values = definition.Attributes;
            foreach (var pair in _overrides)
            {
                if (!pair.Expression.TryEvaluate(context, out var result) || result < 0)
                {
                    return false;
                }
                int value = result.ToInt();
                switch (pair.Attribute)
                {
                    case SpawnAttribute.AttackDamage: values.AttackDamage = value; break;
                    case SpawnAttribute.MaxHealth:
                        if (value < 1) return false;
                        values.Health = values.MaxHealth = value;
                        break;
                    case SpawnAttribute.Armor: values.Armor = value; break;
                    case SpawnAttribute.MagicResist: values.MagicResist = value; break;
                    case SpawnAttribute.AbilityPower: values.AbilityPower = value; break;
                }
            }
            var position = _position(context).Vector;
            return context.Battle.GetSystem<BattleSummonSystem>().Spawn(owner, definition, values, position, Data);
        }
    }
}
