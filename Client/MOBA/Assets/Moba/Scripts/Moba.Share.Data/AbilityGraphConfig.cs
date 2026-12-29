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
            if (ability.InputMode is nameof(AbilityInputMode.Charge) or nameof(AbilityInputMode.Toggle)
                || ability.Conflict?.Group == AbilityActivationGroup.Independent || ability.MaxCharges != 0)
            {
                throw new InvalidDataException("节点图需要独占、普通冷却的单次、引导或按住施法。");
            }
            var sequences = new int[(int)AbilityCallback.AbilityAbortSeq + 1][];
            for (int i = 0; i < sequences.Length; ++i)
            {
                sequences[i] = Sequence((AbilityCallback)i);
            }
            var graph = new AbilityGraphDefinition(AbilityVariableConfig.Build(Variables), sequences,
                AbilityNodeConfig.Build(Nodes), Enum.Parse<AbilityTargetType>(ability.TargetType),
                ability.IsBasicAttack ? Enum.Parse<BasicAttackType>(ability.AttackType) : null);
            if (graph.HasChannel && (ability.ManaCostTiming != AbilityCastTiming.WindupEnd ||
                ability.CooldownStartTiming != AbilityCastTiming.WindupEnd ||
                !ability.ResolveTags().HasTag(BattleTags.Ability_Skill_Channel)))
            {
                throw new InvalidDataException("Channel 需要引导标签，扣蓝和冷却必须在前摇结束时提交。");
            }
            if ((ability.InputMode == nameof(AbilityInputMode.Hold)) != (graph.HoldDuration > 0))
            {
                throw new InvalidDataException("按住技能的提交入口必须是绑定本次动作的自身 CreateBuff。");
            }
            if (graph.HasDashHit && ability.Shape.Width <= 0)
            {
                throw new InvalidDataException("Dash 命中需要正数路径宽度。");
            }
            if (graph.HasCircle && (ability.TargetType is not (nameof(AbilityTargetType.Point) or nameof(AbilityTargetType.Self))
                || ability.Shape.Radius <= 0))
            {
                throw new InvalidDataException("ForEachEnemyInCircle 需要 Point 或 Self 目标和正数半径。");
            }
            if (graph.HasDash && (ability.ManaCostTiming != AbilityCastTiming.WindupEnd ||
                ability.CooldownStartTiming != AbilityCastTiming.WindupEnd ||
                !ability.ResolveTags().HasTag(BattleTags.Ability_Skill_Displacement)))
            {
                throw new InvalidDataException("Dash 需要位移标签，扣蓝和冷却必须在前摇结束时提交。");
            }
            return graph;
        }
    }

    [Serializable, DataContract]
    public sealed class BuffGraphConfig
    {
        [DataMember(Name = "inputs", Order = 0)] public AbilityVariableConfig[] Inputs;
        [DataMember(Name = "variables", Order = 1)] public AbilityVariableConfig[] Variables;
        /// <summary>OnApply 的节点序列。新实例生效时初始化局部变量或执行一次性效果。详见 <see cref="BuffGraph.Apply"/>。</summary>
        [DataMember(Name = "buffApplySeq", Order = 2, EmitDefaultValue = false)] public int[] BuffApplySeq;
        /// <summary>OnRefresh 的节点序列。已有实例续期后执行，保留原有层数和周期进度。详见 <see cref="BuffGraph.Refresh"/>。</summary>
        [DataMember(Name = "buffRefreshSeq", Order = 3, EmitDefaultValue = false)] public int[] BuffRefreshSeq;
        /// <summary>OnStackChanged 的节点序列。层数变化后按新的 StackCount 更新效果。详见 <see cref="BuffGraph.StackChanged"/>。</summary>
        [DataMember(Name = "buffStackChangedSeq", Order = 4, EmitDefaultValue = false)] public int[] BuffStackChangedSeq;
        /// <summary>OnTick 的节点序列。每个周期执行一次，仅此入口可读 TickIndex。详见 <see cref="BuffGraph.Tick"/>。</summary>
        [DataMember(Name = "buffTickSeq", Order = 5, EmitDefaultValue = false)] public int[] BuffTickSeq;
        /// <summary>OnRemove 的节点序列。实例移除时收尾，仅此入口可读 RemoveReason。详见 <see cref="BuffGraph.Remove"/>。</summary>
        [DataMember(Name = "buffRemoveSeq", Order = 6, EmitDefaultValue = false)] public int[] BuffRemoveSeq;
        /// <summary>普攻出手逻辑执行完、进入后摇前的节点序列。详见 <see cref="BuffGraph.OnBasicAttackRecoveryStart"/>。</summary>
        [DataMember(Name = "buffBasicAttackRecoveryStartSeq", Order = 8, EmitDefaultValue = false)] public int[] BuffBasicAttackRecoveryStartSeq;
        [DataMember(Name = "nodes", Order = 7, IsRequired = true)] public AbilityNodeConfig[] Nodes;

        public BuffGraphDefinition Build() => new(AbilityVariableConfig.Build(Variables), AbilityVariableConfig.Build(Inputs),
            new[] { BuffApplySeq, BuffRefreshSeq, BuffStackChangedSeq, BuffTickSeq, BuffRemoveSeq, BuffBasicAttackRecoveryStartSeq }, AbilityNodeConfig.Build(Nodes));
    }

    [Serializable, DataContract]
    public sealed class GraphInputConfig : AbilityVariableConfig
    {
        [DataMember(Name = "value", Order = 2, IsRequired = true)] public string Value;
    }

    [Serializable, DataContract]
    public class AbilityVariableConfig
    {
        internal static AbilityVariableDefinition[] Build(AbilityVariableConfig[] declarations)
        {
            if (declarations == null)
            {
                return Array.Empty<AbilityVariableDefinition>();
            }
            var result = new AbilityVariableDefinition[declarations.Length];
            for (int i = 0; i < result.Length; ++i)
            {
                var item = declarations[i] ?? throw new InvalidDataException("变量声明不能为空。");
                result[i] = new AbilityVariableDefinition(item.Name, item.Type, (item as GraphInputConfig)?.Value);
            }
            return result;
        }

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
        [NodeField("子节点", AbilityNodeKind.Sequence, AbilityNodeKind.Selector, AbilityNodeKind.Parallel, AbilityNodeKind.Branch, AbilityNodeKind.Loop, AbilityNodeKind.ForEachEnemyInCircle, AbilityNodeKind.Dash)]
        [DataMember(Name = "children", Order = 4, EmitDefaultValue = false)] public int[] Children;
        [NodeField("写入目标", AbilityVariableType.Target, AbilityNodeKind.GetTarget, AbilityNodeKind.ForEachEnemyInCircle)]
        [NodeField("写入数值", AbilityVariableType.Number, AbilityNodeKind.Set, AbilityNodeKind.ReadAttribute, AbilityNodeKind.VectorLength)]
        [NodeField("写入向量", AbilityVariableType.Vector, AbilityNodeKind.ReadPosition)]
        [DataMember(Name = "output", Order = 5, EmitDefaultValue = false)] public string Output;
        [NodeField("目标来源", AbilityVariableType.Target, AbilityNodeKind.GetTarget)]
        [NodeField("读取目标", AbilityVariableType.Target, AbilityNodeKind.ReadAttribute, AbilityNodeKind.ReadPosition, AbilityNodeKind.Damage)]
        [NodeField("Buff 持有者", AbilityVariableType.Target, AbilityNodeKind.CreateBuff)]
        [NodeField("读取向量", AbilityVariableType.Vector, AbilityNodeKind.VectorLength)]
        [DataMember(Name = "source", Order = 6, EmitDefaultValue = false)] public string Source;
        [NodeField("目标属性", AbilityNodeKind.ReadAttribute, AbilityNodeKind.AddModifier, Choices = typeof(BattleAttributeId))]
        [DataMember(Name = "attribute", Order = 7, EmitDefaultValue = false)] public string Attribute;
        [NodeField("修正运算", AbilityNodeKind.AddModifier, Choices = typeof(BattleModifierOp))]
        [DataMember(Name = "operation", Order = 33, EmitDefaultValue = false)] public string Operation;
        [NodeField("可选，同一 Buff 实例内区分大小写", AbilityNodeKind.AddModifier)]
        [NodeField("必填，与当前 Buff 内 AddModifier 的 key 一致，区分大小写", AbilityNodeKind.RemoveModifier)]
        [DataMember(Name = "key", Order = 34, EmitDefaultValue = false)] public string Key;
        [NodeField("覆盖持有者普攻的技能 ID，可在 CreateBuff 除 OnRemove 外的回调中使用。", AbilityNodeKind.AddBasicAttackOverride)]
        [DataMember(Name = "abilityId", Order = 32, EmitDefaultValue = false)] public int AbilityId;
        [NodeField("定点表达式", AbilityNodeKind.Set, AbilityNodeKind.Condition, AbilityNodeKind.Loop, AbilityNodeKind.Branch, AbilityNodeKind.Damage)]
        [NodeField("修正数值，每次执行时按当前 Buff 上下文计算", AbilityNodeKind.AddModifier)]
        [NodeField("按 Buff 生效时的属性计算盾量", AbilityNodeKind.AddShield)]
        [DataMember(Name = "expression", Order = 8, EmitDefaultValue = false)] public string Expression;
        [NodeField("护盾类型", AbilityNodeKind.AddShield, Choices = typeof(BattleShieldType))]
        [DataMember(Name = "shieldType", Order = 36, EmitDefaultValue = false)] public string ShieldType;
        [NodeField("OnAbsorb", AbilityNodeKind.AddShield, Port = true)]
        [DataMember(Name = "onAbsorb", Order = 37, EmitDefaultValue = false)] public int OnAbsorb;
        [NodeField("OnBreak", AbilityNodeKind.AddShield, Port = true)]
        [DataMember(Name = "onBreak", Order = 38, EmitDefaultValue = false)] public int OnBreak;
        [NodeField("控制类型，留空表示普通 Buff。控制免疫会拦截整份控制 Buff。", AbilityNodeKind.CreateBuff, Choices = typeof(BattleStatusKind))]
        [DataMember(Name = "control", Order = 39, EmitDefaultValue = false)] public string Control;
        [NodeField("被推者触墙时执行，仅适用于 Knockback。", AbilityNodeKind.CreateBuff, Port = true)]
        [DataMember(Name = "onWallHit", Order = 40, EmitDefaultValue = false)] public int OnWallHit;
        [NodeField("进入后摇或中断时撤掉本次施法创建的效果", AbilityNodeKind.CreateBuff)]
        [DataMember(Name = "bindToAction", Order = 41, EmitDefaultValue = false)] public bool BindToAction;
        [NodeField("持有期间授予的状态标签", AbilityNodeKind.CreateBuff)]
        [DataMember(Name = "tags", Order = 42, EmitDefaultValue = false)] public string[] Tags;
        [NodeField("OnStart", AbilityNodeKind.Dash, AbilityNodeKind.Channel, Port = true)]
        [DataMember(Name = "onStart", Order = 43, EmitDefaultValue = false)] public int OnStart;
        [NodeField("弹射半径（米）", AbilityNodeKind.CreateProjectile)]
        [DataMember(Name = "bounceRadius", Order = 44, EmitDefaultValue = false)] public double BounceRadius;
        [NodeField("引导次数", AbilityNodeKind.Channel)]
        [DataMember(Name = "tickCount", Order = 45, EmitDefaultValue = false)] public int TickCount;
        [NodeField("OnComplete", AbilityNodeKind.Channel, Port = true)]
        [DataMember(Name = "onComplete", Order = 46, EmitDefaultValue = false)] public int OnComplete;
        [NodeField("OnInterrupt", AbilityNodeKind.Channel, Port = true)]
        [DataMember(Name = "onInterrupt", Order = 47, EmitDefaultValue = false)] public int OnInterrupt;
        [NodeField("弹道类型", AbilityNodeKind.CreateProjectile, Choices = typeof(ProjectileType))]
        [DataMember(Name = "projectileType", Order = 17, EmitDefaultValue = false)] public string ProjectileType;
        [NodeField("射程（米）", AbilityNodeKind.CreateProjectile)]
        [DataMember(Name = "range", Order = 18, EmitDefaultValue = false)] public double Range;
        [NodeField("完整宽度（米）", AbilityNodeKind.CreateProjectile)]
        [DataMember(Name = "width", Order = 19, EmitDefaultValue = false)] public double Width;
        [NodeField("循环上限", AbilityNodeKind.Loop)]
        [NodeField("命中上限", AbilityNodeKind.CreateProjectile)]
        [DataMember(Name = "limit", Order = 9, EmitDefaultValue = false)] public int Limit;
        [NodeField("位移速度 m/s", AbilityNodeKind.Dash)]
        [NodeField("弹速 m/s", AbilityNodeKind.CreateProjectile)]
        [DataMember(Name = "speed", Order = 10, EmitDefaultValue = false)] public double Speed;
        [NodeField("伤害类型", AbilityNodeKind.Damage, Choices = typeof(BattleDamageType))]
        [DataMember(Name = "damageType", Order = 11, EmitDefaultValue = false)] public string DamageType;
        [NodeField("单次穿透", AbilityNodeKind.Damage)]
        [DataMember(Name = "penetration", Order = 12, EmitDefaultValue = false)] public int Penetration;
        [NodeField("OnLaunch", AbilityNodeKind.CreateProjectile, Port = true)]
        [DataMember(Name = "onLaunch", Order = 13, EmitDefaultValue = false)] public int OnLaunch;
        [NodeField("OnHit", AbilityNodeKind.CreateProjectile, AbilityNodeKind.Dash, Port = true)]
        [DataMember(Name = "onHit", Order = 14, EmitDefaultValue = false)] public int OnHit;
        [NodeField("OnDestroy", AbilityNodeKind.CreateProjectile, Port = true)]
        [DataMember(Name = "onDestroy", Order = 15, EmitDefaultValue = false)] public int OnDestroy;
        [NodeField("同一施法者、技能和节点再次施加时刷新已有实例", AbilityNodeKind.CreateBuff)]
        [DataMember(Name = "refreshSameSource", Order = 29, EmitDefaultValue = false)] public bool RefreshSameSource;
        [NodeField("持续时间（秒）", AbilityNodeKind.CreateBuff)]
        [DataMember(Name = "duration", Order = 22, EmitDefaultValue = false)] public double Duration;
        [NodeField("周期间隔（秒）", AbilityNodeKind.CreateBuff, AbilityNodeKind.Channel)]
        [DataMember(Name = "tickInterval", Order = 23, EmitDefaultValue = false)] public double TickInterval;
        /// <summary>OnApply 的入口节点 ID。新实例生效时初始化局部变量或执行一次性效果。详见 <see cref="BuffGraph.Apply"/>。</summary>
        [NodeField("持有者在结算时仍存活，新实例才生效并触发一次。\n此时 StackCount 为 1，可用 Input 初始化局部变量，或用 AddBasicAttackOverride 覆盖普攻。\n" +
            "启用 RefreshSameSource 且找到同源实例时改触发 OnRefresh。", AbilityNodeKind.CreateBuff, Port = true)]
        [DataMember(Name = "onApply", Order = 24, EmitDefaultValue = false)] public int OnApply;
        /// <summary>OnRefresh 的入口节点 ID。已有实例续期后执行，保留原有层数和周期进度。详见 <see cref="BuffGraph.Refresh"/>。</summary>
        [NodeField("按 ID 调用 Refresh 或同源续期后触发。到期时间更新为当前时间加本次有效时长。\n保留输入、局部变量、层数和周期进度。不会重新触发 OnApply。", AbilityNodeKind.CreateBuff, Port = true)]
        [DataMember(Name = "onRefresh", Order = 25, EmitDefaultValue = false)] public int OnRefresh;
        /// <summary>OnStackChanged 的入口节点 ID。层数变化后按新的 StackCount 更新效果。详见 <see cref="BuffGraph.StackChanged"/>。</summary>
        [NodeField("SetStacks 改变层数后触发。StackCount 是新的总层数。\n初始赋层和重复设置相同层数均不触发。改层不会自动续期。", AbilityNodeKind.CreateBuff, Port = true)]
        [DataMember(Name = "onStackChanged", Order = 26, EmitDefaultValue = false)] public int OnStackChanged;
        /// <summary>OnTick 的入口节点 ID。每个周期执行一次，仅此入口可读 TickIndex。详见 <see cref="BuffGraph.Tick"/>。</summary>
        [NodeField("引导满一个间隔后首次触发，TickIndex 从 1 开始。最后一次触发后执行 OnComplete。", AbilityNodeKind.Channel, Port = true)]
        [NodeField("生效满一个 tickInterval 后首次触发，TickIndex 从 1 开始，仅在此回调可读。\n刷新保留周期进度。与到期同帧时只触发 OnRemove。", AbilityNodeKind.CreateBuff, Port = true)]
        [DataMember(Name = "onTick", Order = 27, EmitDefaultValue = false)] public int OnTick;
        /// <summary>OnRemove 的入口节点 ID。实例移除时收尾，仅此入口可读 RemoveReason。详见 <see cref="BuffGraph.Remove"/>。</summary>
        [NodeField("到期、持有者死亡、RemoveSelf 消耗或主动移除时触发一次。仅在此回调可读 RemoveReason。\n仍可读取最后的层数和局部变量。整局卸载时跳过此回调。", AbilityNodeKind.CreateBuff, Port = true)]
        [DataMember(Name = "onRemove", Order = 28, EmitDefaultValue = false)] public int OnRemove;
        /// <summary>持有者普攻出手逻辑执行完、进入后摇前触发。参见 <see cref="BuffGraph.OnBasicAttackRecoveryStart"/>。</summary>
        [NodeField("普攻出手逻辑执行完、进入后摇前触发。取消前摇不触发，失明出手仍触发，不等待弹道命中。\n可读取 AttackTarget、AttackDamage。IsAttackOverride 为 1 表示本击使用了当前 Buff 的普攻覆盖。", AbilityNodeKind.CreateBuff, Port = true)]
        [DataMember(Name = "onBasicAttackRecoveryStart", Order = 31, EmitDefaultValue = false)] public int OnBasicAttackRecoveryStart;
        [NodeField("创建时按值传入", AbilityNodeKind.CreateProjectile, AbilityNodeKind.CreateBuff)]
        [DataMember(Name = "inputs", Order = 20, EmitDefaultValue = false)] public GraphInputConfig[] Inputs;
        [NodeField("每个 Buff 的局部变量", AbilityNodeKind.CreateBuff)]
        [NodeField("每枚弹道的局部变量", AbilityNodeKind.CreateProjectile)]
        [DataMember(Name = "variables", Order = 21, EmitDefaultValue = false)] public AbilityVariableConfig[] Variables;
        [NodeField("表现绑定", AbilityNodeKind.CreateProjectile, AbilityNodeKind.CreateBuff, AbilityNodeKind.Dash, AbilityNodeKind.Channel)]
        [DataMember(Name = "presentation", Order = 32, EmitDefaultValue = false)] public PresentationBindings Presentation;
        [NodeField("卡片摘要")]
        [DataMember(Name = "summary", Order = 16, EmitDefaultValue = false)] public string Summary;

        internal static AbilityNodeDefinition[] Build(AbilityNodeConfig[] nodes)
        {
            if (nodes == null || nodes.Length is 0 or > 128)
            {
                throw new InvalidDataException("节点图需要 1～128 个节点。");
            }
            var result = new AbilityNodeDefinition[nodes.Length];
            for (int i = 0; i < result.Length; ++i)
            {
                var n = nodes[i] ?? throw new InvalidDataException("节点不能为空。");
                if (!AbilityConfig.ValidNumber(n.Speed) || !AbilityConfig.ValidNumber(n.Range) || !AbilityConfig.ValidNumber(n.Width) ||
                    !AbilityConfig.ValidNumber(n.BounceRadius))
                {
                    throw new InvalidDataException($"节点 {n.Id} 的速度、射程、宽度或弹射半径无效。");
                }
                if (!AbilityConfig.ValidNumber(n.Duration) || !AbilityConfig.ValidNumber(n.TickInterval))
                {
                    throw new InvalidDataException($"节点 {n.Id} 的持续时间或周期间隔无效。");
                }
                result[i] = new AbilityNodeDefinition(n.Id, n.Type, n.Children, n.Output, n.Source, n.Attribute, n.Expression,
                    n.Limit, (FixedPoint)n.Speed, n.DamageType, n.Penetration, n.OnLaunch, n.OnHit, n.OnDestroy,
                    AbilityVariableConfig.Build(n.Inputs), AbilityVariableConfig.Build(n.Variables),
                    n.ProjectileType, (FixedPoint)n.Range, (FixedPoint)n.Width,
                    duration: (FixedPoint)n.Duration, tickInterval: (FixedPoint)n.TickInterval,
                    onApply: n.OnApply, onRefresh: n.OnRefresh, onStackChanged: n.OnStackChanged, onTick: n.OnTick, onRemove: n.OnRemove,
                    onBasicAttackRecoveryStart: n.OnBasicAttackRecoveryStart, refreshSameSource: n.RefreshSameSource,
                    abilityId: n.AbilityId, operation: n.Operation, key: n.Key,
                    shieldType: n.ShieldType, onAbsorb: n.OnAbsorb, onBreak: n.OnBreak, control: n.Control, onWallHit: n.OnWallHit,
                    bindToAction: n.BindToAction, tags: n.Tags, onStart: n.OnStart,
                    bounceRadius: (FixedPoint)n.BounceRadius, tickCount: n.TickCount, onComplete: n.OnComplete, onInterrupt: n.OnInterrupt);
            }
            return result;
        }
    }
}
