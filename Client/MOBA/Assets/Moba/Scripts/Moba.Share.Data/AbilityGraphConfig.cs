using System;
using System.IO;
using System.Runtime.Serialization;
using FixedNumerics;
using Moba.Battle;

namespace Moba.Share.Data
{
    [Serializable, DataContract]
    public sealed class AbilityGraphConfig
    {
        [DataMember(Name = "variables", Order = 0)] public AbilityVariableConfig[] Variables = Array.Empty<AbilityVariableConfig>();
        [DataMember(Name = "abilityInitSeq", Order = 1, EmitDefaultValue = false)] public int[] AbilityInitSeq;
        [DataMember(Name = "abilityWindupStartSeq", Order = 2, EmitDefaultValue = false)] public int[] AbilityWindupStartSeq;
        [DataMember(Name = "abilityWindupEndSeq", Order = 3, EmitDefaultValue = false)] public int[] AbilityWindupEndSeq;
        [DataMember(Name = "abilityRecoveryStartSeq", Order = 4, EmitDefaultValue = false)] public int[] AbilityRecoveryStartSeq;
        [DataMember(Name = "abilityRecoveryEndSeq", Order = 5, EmitDefaultValue = false)] public int[] AbilityRecoveryEndSeq;
        [DataMember(Name = "abilityAbortSeq", Order = 6, EmitDefaultValue = false)] public int[] AbilityAbortSeq;
        [DataMember(Name = "nodes", Order = 7, IsRequired = true)] public AbilityNodeConfig[] Nodes = Array.Empty<AbilityNodeConfig>();

        public ref int[] Sequence(AbilityCallback callback)
        {
            switch (callback)
            {
                case AbilityCallback.AbilityInitSeq: return ref AbilityInitSeq;
                case AbilityCallback.AbilityWindupStartSeq: return ref AbilityWindupStartSeq;
                case AbilityCallback.AbilityWindupEndSeq: return ref AbilityWindupEndSeq;
                case AbilityCallback.AbilityRecoveryStartSeq: return ref AbilityRecoveryStartSeq;
                case AbilityCallback.AbilityRecoveryEndSeq: return ref AbilityRecoveryEndSeq;
                case AbilityCallback.AbilityAbortSeq: return ref AbilityAbortSeq;
                default: throw new ArgumentOutOfRangeException(nameof(callback));
            }
        }

        internal AbilityGraphDefinition Build(AbilityConfig ability)
        {
            if (ability.InputMode is nameof(AbilityInputMode.Hold) or nameof(AbilityInputMode.Charge) or nameof(AbilityInputMode.Toggle)
                || ability.Conflict?.Group == AbilityActivationGroup.Independent || ability.MaxCharges != 0)
                throw new InvalidDataException("首版节点图仅支持独占、普通冷却的单次施法。");
            if (Nodes == null || Nodes.Length is 0 or > 128) throw new InvalidDataException("技能图需要 1～128 个节点。");
            var variables = new AbilityVariableDefinition[Variables?.Length ?? 0];
            for (int i = 0; i < variables.Length; ++i)
            {
                var variable = Variables[i] ?? throw new InvalidDataException("局部变量声明不能为空。");
                variables[i] = new AbilityVariableDefinition(variable.Name, variable.Type);
            }
            var sequences = new int[(int)AbilityCallback.AbilityAbortSeq + 1][];
            for (int i = 0; i < sequences.Length; ++i) sequences[i] = Sequence((AbilityCallback)i);
            var nodes = new AbilityNodeDefinition[Nodes.Length];
            for (int i = 0; i < nodes.Length; ++i)
            {
                var n = Nodes[i] ?? throw new InvalidDataException("技能节点不能为空。");
                if (!AbilityConfig.ValidNumber(n.Speed)) throw new InvalidDataException($"节点 {n.Id} 的弹速无效。");
                nodes[i] = new AbilityNodeDefinition(n.Id, n.Type, n.Children, n.Output, n.Source, n.Attribute, n.Expression,
                    n.Limit, (FixedPoint)n.Speed, n.DamageType, n.Penetration, n.OnLaunch, n.OnHit, n.OnDestroy);
            }
            bool directional = ability.TargetType == nameof(AbilityTargetType.Direction) && ability.Shape.Width >= 0.0002;
            return new AbilityGraphDefinition(variables, sequences, nodes, directional);
        }
    }

    [Serializable, DataContract]
    public sealed class AbilityVariableConfig
    {
        [DataMember(Name = "name", Order = 0, IsRequired = true)] public string Name;
        public AbilityVariableType Type;

        [DataMember(Name = "type", Order = 1, IsRequired = true)]
        private string TypeName
        {
            get => Type.ToString();
            set => Type = BattleRulesConfig.Parse<AbilityVariableType>(value, "variable.type");
        }
    }

    // 同一个序列化字段可按节点类型提供不同的输入方式。未限定类型时对所有节点可见。
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
    public sealed class NodeFieldAttribute : Attribute
    {
        public readonly string Label;
        public readonly AbilityNodeKind[] Kinds;
        public readonly AbilityVariableType? Variable;
        public Type Choices { get; set; }
        public bool Port { get; set; }

        public NodeFieldAttribute(string label, params AbilityNodeKind[] kinds)
        {
            Label = label;
            Kinds = kinds;
        }

        public NodeFieldAttribute(string label, AbilityVariableType variable, params AbilityNodeKind[] kinds)
            : this(label, kinds) => Variable = variable;
    }

    [Serializable, DataContract]
    public sealed class AbilityNodeConfig
    {
        [DataMember(Name = "id", Order = 0, IsRequired = true)] public int Id;
        [DataMember(Name = "type", Order = 1, IsRequired = true)] public string Type;
        [DataMember(Name = "x", Order = 2)] public int X;
        [DataMember(Name = "y", Order = 3)] public int Y;
        [NodeField("子节点", AbilityNodeKind.Sequence, AbilityNodeKind.Selector, AbilityNodeKind.Parallel, AbilityNodeKind.Branch, AbilityNodeKind.Loop)]
        [DataMember(Name = "children", Order = 4, EmitDefaultValue = false)] public int[] Children;
        [NodeField("写入目标", AbilityVariableType.Target, AbilityNodeKind.GetTarget)]
        [NodeField("写入数值", AbilityVariableType.Number, AbilityNodeKind.Set, AbilityNodeKind.ReadAttribute, AbilityNodeKind.VectorLength)]
        [NodeField("写入向量", AbilityVariableType.Vector, AbilityNodeKind.ReadPosition)]
        [DataMember(Name = "output", Order = 5, EmitDefaultValue = false)] public string Output;
        [NodeField("目标来源", AbilityNodeKind.GetTarget, Choices = typeof(AbilityTargetSource))]
        [NodeField("读取目标", AbilityVariableType.Target, AbilityNodeKind.ReadAttribute, AbilityNodeKind.ReadPosition, AbilityNodeKind.Damage)]
        [NodeField("读取向量", AbilityVariableType.Vector, AbilityNodeKind.VectorLength)]
        [DataMember(Name = "source", Order = 6, EmitDefaultValue = false)] public string Source;
        [NodeField("目标属性", AbilityNodeKind.ReadAttribute, Choices = typeof(BattleAttributeId))]
        [DataMember(Name = "attribute", Order = 7, EmitDefaultValue = false)] public string Attribute;
        [NodeField("定点表达式", AbilityNodeKind.Set, AbilityNodeKind.Condition, AbilityNodeKind.Loop, AbilityNodeKind.Branch, AbilityNodeKind.Damage)]
        [DataMember(Name = "expression", Order = 8, EmitDefaultValue = false)] public string Expression;
        [NodeField("循环上限", AbilityNodeKind.Loop)]
        [NodeField("命中上限", AbilityNodeKind.LaunchLinear)]
        [DataMember(Name = "limit", Order = 9, EmitDefaultValue = false)] public int Limit;
        [NodeField("弹速 m/s", AbilityNodeKind.LaunchLinear)]
        [DataMember(Name = "speed", Order = 10, EmitDefaultValue = false)] public double Speed;
        [NodeField("伤害类型", AbilityNodeKind.Damage, Choices = typeof(BattleDamageType))]
        [DataMember(Name = "damageType", Order = 11, EmitDefaultValue = false)] public string DamageType;
        [NodeField("单次穿透", AbilityNodeKind.Damage)]
        [DataMember(Name = "penetration", Order = 12, EmitDefaultValue = false)] public int Penetration;
        [NodeField("OnLaunch", AbilityNodeKind.LaunchLinear, Port = true)]
        [DataMember(Name = "onLaunch", Order = 13, EmitDefaultValue = false)] public int OnLaunch;
        [NodeField("OnHit", AbilityNodeKind.LaunchLinear, Port = true)]
        [DataMember(Name = "onHit", Order = 14, EmitDefaultValue = false)] public int OnHit;
        [NodeField("OnDestroy", AbilityNodeKind.LaunchLinear, Port = true)]
        [DataMember(Name = "onDestroy", Order = 15, EmitDefaultValue = false)] public int OnDestroy;
        [NodeField("卡片摘要")]
        [DataMember(Name = "summary", Order = 16, EmitDefaultValue = false)] public string Summary;
    }
}
