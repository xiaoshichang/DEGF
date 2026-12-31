using System;
using System.IO;
using System.Runtime.Serialization;
using FixedNumerics;
using Moba.Battle;

namespace Moba.Share.Data
{
    /// <inheritdoc cref="AbilityCallback"/>
    [Serializable, DataContract]
    public sealed class AbilityGraphConfig
    {
        [DataMember(Name = "variables", Order = 0)] public AbilityVariableConfig[] Variables = Array.Empty<AbilityVariableConfig>();
        /// <inheritdoc cref="AbilityCallback.AbilityInitSeq"/>
        [DataMember(Name = "abilityInitSeq", Order = 1, EmitDefaultValue = false)] public int[] AbilityInitSeq;
        /// <inheritdoc cref="AbilityCallback.AbilityWindupStartSeq"/>
        [DataMember(Name = "abilityWindupStartSeq", Order = 2, EmitDefaultValue = false)] public int[] AbilityWindupStartSeq;
        /// <inheritdoc cref="AbilityCallback.AbilityWindupEndSeq"/>
        [DataMember(Name = "abilityWindupEndSeq", Order = 3, EmitDefaultValue = false)] public int[] AbilityWindupEndSeq;
        /// <inheritdoc cref="AbilityCallback.AbilityRecoveryStartSeq"/>
        [DataMember(Name = "abilityRecoveryStartSeq", Order = 4, EmitDefaultValue = false)] public int[] AbilityRecoveryStartSeq;
        /// <inheritdoc cref="AbilityCallback.AbilityRecoveryEndSeq"/>
        [DataMember(Name = "abilityRecoveryEndSeq", Order = 5, EmitDefaultValue = false)] public int[] AbilityRecoveryEndSeq;
        /// <inheritdoc cref="AbilityCallback.AbilityAbortSeq"/>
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

        internal AbilityGraphDefinition Build(AbilityConfig ability, Func<int, BuffGraphDefinition> resolve, SkillObjectDefinitions objects)
        {
            bool toggle = ability.InputMode == nameof(AbilityInputMode.Toggle);
            if (toggle && ability.MaxCharges != 0 ||
                toggle != (ability.Conflict?.Group == AbilityActivationGroup.Independent))
            {
                throw new InvalidDataException("开关技能需要 Independent 且不支持充能，其他技能图需要独占激活。");
            }
            var sequences = new int[Enum.GetValues(typeof(AbilityCallback)).Length][];
            for (int i = 0; i < sequences.Length; ++i)
            {
                sequences[i] = Sequence((AbilityCallback)i);
            }
            var graph = new AbilityGraphDefinition(AbilityVariableConfig.Build(Variables), sequences,
                AbilityNodeConfig.Build(Nodes, resolve, objects), Enum.Parse<AbilityTargetType>(ability.TargetType),
                ability.IsBasicAttack ? Enum.Parse<BasicAttackType>(ability.AttackType) : null);
            if (toggle != (graph.ToggleBuffId != 0))
            {
                throw new InvalidDataException("Toggle 输入与开关绑定必须一起配置。");
            }
            if (graph.CanSuspend && (ability.IsBasicAttack || toggle))
                throw new InvalidDataException("只有独占主动作的主动技能允许跨帧执行。");
            if (graph.HasChannel && (ability.ManaCostTiming != AbilityCastTiming.WindupEnd ||
                ability.CooldownStartTiming != AbilityCastTiming.WindupEnd ||
                !ability.ResolveTags().HasTag(BattleTags.Ability_Skill_Channel)))
            {
                throw new InvalidDataException("Channel 需要引导标签，扣蓝和冷却必须在前摇结束时提交。");
            }
            if ((ability.InputMode == nameof(AbilityInputMode.Hold)) != (graph.HoldDuration > 0))
            {
                throw new InvalidDataException("按住技能的提交入口必须以绑定本次动作的自身 CreateBuff 开始。");
            }
            if (graph.UsesKnockback && (ability.Shape.Distance <= 0 || ability.Shape.Width <= 0 ||
                ability.TargetType != nameof(AbilityTargetType.Enemy)))
                throw new InvalidDataException("独立击退需要敌方单体目标、正数路径宽度和击退距离。");
            if (graph.HasDashHit && ability.Shape.Width <= 0)
            {
                throw new InvalidDataException("Dash 命中需要正数路径宽度。");
            }
            if (graph.HasSector && ability.Shape.AngleDegrees <= 0)
            {
                throw new InvalidDataException("扇形查询需要技能配置扇形夹角。");
            }
            if (graph.NeedsRadius && ability.Shape.Radius <= 0)
            {
                throw new InvalidDataException("范围节点需要正数半径。");
            }
            if (graph.HasBlink && !ability.ResolveTags().HasTag(BattleTags.Ability_Skill_Displacement_Blink))
            {
                throw new InvalidDataException("Blink 需要闪现标签。");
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

    /// <inheritdoc cref="BuffCallback"/>
    [Serializable, DataContract]
    public sealed class BuffGraphConfig
    {
        [DataMember(Name = "inputs", Order = 0, EmitDefaultValue = false)] public BuffInputConfig[] Inputs;
        [DataMember(Name = "variables", Order = 1, EmitDefaultValue = false)] public AbilityVariableConfig[] Variables;
        /// <inheritdoc cref="BuffCallback.BuffCreateSeq"/>
        [DataMember(Name = "buffCreateSeq", Order = 2, EmitDefaultValue = false)] public int[] BuffCreateSeq;
        /// <inheritdoc cref="BuffCallback.BuffApplySeq"/>
        [DataMember(Name = "buffApplySeq", Order = 3, EmitDefaultValue = false)] public int[] BuffApplySeq;
        /// <inheritdoc cref="BuffCallback.BuffStackChangedSeq"/>
        [DataMember(Name = "buffStackChangedSeq", Order = 4, EmitDefaultValue = false)] public int[] BuffStackChangedSeq;
        /// <inheritdoc cref="BuffCallback.BuffTickSeq"/>
        [DataMember(Name = "buffTickSeq", Order = 5, EmitDefaultValue = false)] public int[] BuffTickSeq;
        /// <inheritdoc cref="BuffCallback.BuffRemoveSeq"/>
        [DataMember(Name = "buffRemoveSeq", Order = 6, EmitDefaultValue = false)] public int[] BuffRemoveSeq;
        /// <inheritdoc cref="BuffCallback.BuffBasicAttackRecoveryStartSeq"/>
        [DataMember(Name = "buffBasicAttackRecoveryStartSeq", Order = 8, EmitDefaultValue = false)] public int[] BuffBasicAttackRecoveryStartSeq;
        /// <inheritdoc cref="BuffCallback.BuffWallHitSeq"/>
        [DataMember(Name = "buffWallHitSeq", Order = 9, EmitDefaultValue = false)] public int[] BuffWallHitSeq;
        /// <inheritdoc cref="BuffCallback.BuffAbilityCommitSeq"/>
        [DataMember(Name = "buffAbilityCommitSeq", Order = 11, EmitDefaultValue = false)] public int[] BuffAbilityCommitSeq;
        /// <inheritdoc cref="BuffCallback.OnDamageTakenSeq"/>
        [DataMember(Name = "onDamageTakenSeq", Order = 12, EmitDefaultValue = false)] public int[] OnDamageTakenSeq;
        /// <inheritdoc cref="BuffCallback.OnOwnerDeathSeq"/>
        [DataMember(Name = "onOwnerDeathSeq", Order = 14, EmitDefaultValue = false)] public int[] OnOwnerDeathSeq;
        /// <inheritdoc cref="BuffCallback.BeforeBasicAttackResultSeq"/>
        [DataMember(Name = "beforeBasicAttackResultSeq", Order = 13, EmitDefaultValue = false)] public int[] BeforeBasicAttackResultSeq;
        /// <inheritdoc cref="BuffCallback.AfterBasicAttackResultSeq"/>
        [DataMember(Name = "afterBasicAttackResultSeq", Order = 10, EmitDefaultValue = false)] public int[] AfterBasicAttackResultSeq;
        [DataMember(Name = "nodes", Order = 7, IsRequired = true)] public AbilityNodeConfig[] Nodes = Array.Empty<AbilityNodeConfig>();

        public ref int[] Sequence(BuffCallback callback)
        {
            switch (callback)
            {
                case BuffCallback.BuffCreateSeq: return ref BuffCreateSeq;
                case BuffCallback.BuffApplySeq: return ref BuffApplySeq;
                case BuffCallback.BuffStackChangedSeq: return ref BuffStackChangedSeq;
                case BuffCallback.BuffTickSeq: return ref BuffTickSeq;
                case BuffCallback.BuffRemoveSeq: return ref BuffRemoveSeq;
                case BuffCallback.BuffBasicAttackRecoveryStartSeq: return ref BuffBasicAttackRecoveryStartSeq;
                case BuffCallback.BuffAbilityCommitSeq: return ref BuffAbilityCommitSeq;
                case BuffCallback.OnDamageTakenSeq: return ref OnDamageTakenSeq;
                case BuffCallback.OnOwnerDeathSeq: return ref OnOwnerDeathSeq;
                case BuffCallback.BeforeBasicAttackResultSeq: return ref BeforeBasicAttackResultSeq;
                case BuffCallback.AfterBasicAttackResultSeq: return ref AfterBasicAttackResultSeq;
                case BuffCallback.BuffWallHitSeq: return ref BuffWallHitSeq;
                default: throw new ArgumentOutOfRangeException(nameof(callback));
            }
        }

        internal BuffGraphDefinition Build(BuffConfig buff, Func<int, BuffGraphDefinition> resolve)
        {
            var sequences = new int[Enum.GetValues(typeof(BuffCallback)).Length][];
            for (int i = 0; i < sequences.Length; ++i)
            {
                sequences[i] = Sequence((BuffCallback)i);
            }
            var nodes = Nodes is { Length: 0 } ? Array.Empty<AbilityNodeDefinition>() : AbilityNodeConfig.Build(Nodes, resolve);
            return new BuffGraphDefinition(AbilityVariableConfig.Build(Variables), AbilityVariableConfig.Build(Inputs), sequences, nodes,
                buff.Id, (FixedPoint)buff.Duration, (FixedPoint)buff.TickInterval,
                buff.MergeSameSource, buff.Tags, Math.Max(1, buff.MaxStacks), buff.TickCount, buff.Passive);
        }
    }

    [Serializable, DataContract]
    public sealed class BuffInputConfig : AbilityVariableConfig
    {
        [DataMember(Name = "defaultValue", Order = 2, EmitDefaultValue = false)] public string DefaultValue;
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
                string value = item is BuffInputConfig buff ? buff.DefaultValue : (item as GraphInputConfig)?.Value;
                result[i] = new AbilityVariableDefinition(item.Name, item.Type, value);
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
        /// <summary>Dash.OnLand 沿用前摇结束上下文。范围查询 OnTarget 沿用上游上下文，每次先写入 Output（Target）和可选的 DistanceOutput（Number）。</summary>
        [NodeField("子节点", AbilityNodeKind.Sequence, AbilityNodeKind.Selector, AbilityNodeKind.Parallel, AbilityNodeKind.Branch, AbilityNodeKind.Loop, AbilityNodeKind.ForEachEnemyInCircle, AbilityNodeKind.ForEachEnemyInSector, AbilityNodeKind.Dash)]
        [DataMember(Name = "children", Order = 4, EmitDefaultValue = false)] public int[] Children;
        [NodeField("写入目标", AbilityVariableType.Target, AbilityNodeKind.GetTarget, AbilityNodeKind.ForEachEnemyInCircle, AbilityNodeKind.ForEachEnemyInSector)]
        [NodeField("写入数值", AbilityVariableType.Number, AbilityNodeKind.Set, AbilityNodeKind.ReadAttribute,
            AbilityNodeKind.VectorLength, AbilityNodeKind.ReadBuff)]
        [NodeField("写入向量", AbilityVariableType.Vector, AbilityNodeKind.ReadPosition)]
        [DataMember(Name = "output", Order = 5, EmitDefaultValue = false)] public string Output;
        [NodeField("目标来源", AbilityVariableType.Target, AbilityNodeKind.GetTarget)]
        [NodeField("读取目标", AbilityVariableType.Target, AbilityNodeKind.ReadAttribute, AbilityNodeKind.ReadPosition, AbilityNodeKind.Damage, AbilityNodeKind.Heal, AbilityNodeKind.CheckTeam, AbilityNodeKind.Cleanse)]
        [NodeField("Buff 持有者", AbilityVariableType.Target, AbilityNodeKind.CreateBuff, AbilityNodeKind.ReadBuff, AbilityNodeKind.RemoveBuff)]
        [NodeField("读取向量", AbilityVariableType.Vector, AbilityNodeKind.VectorLength, AbilityNodeKind.Blink)]
        [DataMember(Name = "source", Order = 6, EmitDefaultValue = false)] public string Source;
        [NodeField("施加者，留空使用 Caster", AbilityVariableType.Target, AbilityNodeKind.ReadBuff, AbilityNodeKind.RemoveBuff)]
        [DataMember(Name = "caster", Order = 55, EmitDefaultValue = false)] public string Caster;
        [NodeField("Buff 属性", AbilityNodeKind.ReadBuff, Choices = typeof(BuffAttribute))]
        [NodeField("目标属性", AbilityNodeKind.ReadAttribute, AbilityNodeKind.AddModifier, Choices = typeof(BattleAttributeId))]
        [DataMember(Name = "attribute", Order = 7, EmitDefaultValue = false)] public string Attribute;
        [NodeField("修正运算", AbilityNodeKind.AddModifier, Choices = typeof(BattleModifierOp))]
        [DataMember(Name = "operation", Order = 33, EmitDefaultValue = false)] public string Operation;
        [NodeField("可选，同一 Buff 实例内区分大小写", AbilityNodeKind.AddModifier)]
        [NodeField("必填，与当前 Buff 内 AddModifier 的 key 一致，区分大小写", AbilityNodeKind.RemoveModifier)]
        [DataMember(Name = "key", Order = 34, EmitDefaultValue = false)] public string Key;
        [NodeField("要覆盖或撤销覆盖的槽位", AbilityNodeKind.AddAbilityOverride, AbilityNodeKind.RemoveAbilityOverride)]
        [DataMember(Name = "slot", Order = 60, EmitDefaultValue = false)] public string Slot;
        [NodeField("覆盖持有者槽位的技能 ID，可在 Buff 图除 OnRemove 外的回调中使用。", AbilityNodeKind.AddAbilityOverride)]
        [DataMember(Name = "abilityId", Order = 32, EmitDefaultValue = false)] public int AbilityId;
        [NodeField("普攻附伤表达式（不参与基础倍率）", AbilityNodeKind.Damage)]
        [DataMember(Name = "bonusExpression", Order = 71, EmitDefaultValue = false)] public string BonusExpression;
        [NodeField("定点表达式", AbilityNodeKind.Set, AbilityNodeKind.Condition, AbilityNodeKind.Loop, AbilityNodeKind.Branch, AbilityNodeKind.Damage, AbilityNodeKind.Heal)]
        [NodeField("修正数值，每次执行时按当前 Buff 上下文计算", AbilityNodeKind.AddModifier)]
        [NodeField("按 Buff 生效时的属性计算盾量", AbilityNodeKind.AddShield)]
        [NodeField("当前 Buff 的目标层数，表达式结果必须为正整数。设为 1 可重置层数。", AbilityNodeKind.SetStacks)]
        [DataMember(Name = "expression", Order = 8, EmitDefaultValue = false)] public string Expression;
        [NodeField("护盾类型", AbilityNodeKind.AddShield, Choices = typeof(BattleShieldType))]
        [DataMember(Name = "shieldType", Order = 36, EmitDefaultValue = false)] public string ShieldType;
        /// <summary>本盾吸收伤害后触发。Buff 通用上下文，另有 Attacker（Target）、IncomingDirection（Vector）、AbsorbedDamage、IsBasicAttack 和 IsDerived（Number）。</summary>
        [NodeField("本盾吸收伤害后触发。", AbilityNodeKind.AddShield, Port = true)]
        [DataMember(Name = "onAbsorb", Order = 37, EmitDefaultValue = false)] public int OnAbsorb;
        /// <summary>护盾耗尽，在 OnAbsorb 之后触发。仅 Buff 通用上下文，不带 OnAbsorb 的参数。</summary>
        [NodeField("护盾耗尽，在 OnAbsorb 之后触发。", AbilityNodeKind.AddShield, Port = true)]
        [DataMember(Name = "onBreak", Order = 38, EmitDefaultValue = false)] public int OnBreak;
        [NodeField("独立 Buff 配置", AbilityNodeKind.CreateLink, AbilityNodeKind.CreateBuff, AbilityNodeKind.ReadBuff, AbilityNodeKind.RemoveBuff)]
        [DataMember(Name = "buffId", Order = 39, EmitDefaultValue = false)] public int BuffId;
        [NodeField("断链距离（米）", AbilityNodeKind.CreateLink)]
        [DataMember(Name = "linkRange", Order = 70, EmitDefaultValue = false)] public double LinkRange;
        [NodeField("生命周期绑定（Toggle 按 Buff 时长续费）", AbilityNodeKind.CreateBuff, Choices = typeof(BuffLifetimeBinding))]
        [DataMember(Name = "lifetimeBinding", Order = 41, EmitDefaultValue = false)] public string LifetimeBinding;
        [NodeField("写入距离", AbilityVariableType.Number, AbilityNodeKind.ForEachEnemyInSector, AbilityNodeKind.ForEachEnemyInCircle)]
        [DataMember(Name = "distanceOutput", Order = 59, EmitDefaultValue = false)] public string DistanceOutput;
        /// <summary>伤害已被接受，包含护盾全额吸收。施法上下文和 HitTarget（Target）。普攻额外提供 AttackDamage（Number）。</summary>
        [NodeField("伤害已被接受，包含护盾全额吸收。", AbilityNodeKind.Damage, Port = true)]
        [DataMember(Name = "onApplied", Order = 56, EmitDefaultValue = false)] public int OnApplied;
        /// <summary>本次伤害的击杀已确认。施法上下文和 HitTarget（Target，击杀目标）。</summary>
        [NodeField("本次伤害的击杀已确认。", AbilityNodeKind.Damage, Port = true)]
        [DataMember(Name = "onKill", Order = 57, EmitDefaultValue = false)] public int OnKill;
        [NodeField("最短刷新间隔（秒）", AbilityNodeKind.ResetCooldown)]
        [DataMember(Name = "minInterval", Order = 58, EmitDefaultValue = false)] public double MinInterval;
        [NodeField("圆心，默认落点或自身", AbilityVariableType.Vector, AbilityNodeKind.ForEachEnemyInCircle, AbilityNodeKind.ForEachEnemyInSector)]
        [DataMember(Name = "center", Order = 48, EmitDefaultValue = false)] public string Center;
        [NodeField("排除目标", AbilityVariableType.Target, AbilityNodeKind.CreateProjectile, AbilityNodeKind.ForEachEnemyInCircle, AbilityNodeKind.ForEachEnemyInSector)]
        [DataMember(Name = "exclude", Order = 49, EmitDefaultValue = false)] public string Exclude;
        [NodeField("半径（米），0 使用技能半径或扇形射程", AbilityNodeKind.ForEachEnemyInCircle, AbilityNodeKind.ForEachEnemyInSector)]
        [DataMember(Name = "radius", Order = 50, EmitDefaultValue = false)] public double Radius;
        [NodeField("召唤物", AbilityNodeKind.SpawnUnit)]
        [DataMember(Name = "summonId", Order = 80, EmitDefaultValue = false)] public int SummonId;
        [NodeField("创建位置", AbilityVariableType.Vector, AbilityNodeKind.SpawnUnit)]
        [DataMember(Name = "position", Order = 81, EmitDefaultValue = false)] public string Position;
        [NodeField("主人同类上限", AbilityNodeKind.SpawnUnit)]
        [DataMember(Name = "maxCount", Order = 82, EmitDefaultValue = false)] public int MaxCount;
        [NodeField("主人死亡时撤销", AbilityNodeKind.SpawnUnit)]
        [DataMember(Name = "removeOnOwnerDeath", Order = 83, EmitDefaultValue = false)] public bool RemoveOnOwnerDeath;
        [NodeField("出生属性覆盖", AbilityNodeKind.SpawnUnit)]
        [DataMember(Name = "attributeOverrides", Order = 84, EmitDefaultValue = false)] public SpawnAttributeConfig[] AttributeOverrides;
        [NodeField("溢出转通用盾比例", AbilityNodeKind.Heal)]
        [DataMember(Name = "overflowShieldRatio", Order = 63, EmitDefaultValue = false)] public double OverflowShieldRatio;
        [NodeField("溢出盾上限", AbilityNodeKind.Heal)]
        [DataMember(Name = "overflowShieldCap", Order = 64, EmitDefaultValue = false)] public int OverflowShieldCap;
        [NodeField("溢出盾持续秒数", AbilityNodeKind.Heal)]
        [NodeField("持续时间（秒）", AbilityNodeKind.SpawnUnit, AbilityNodeKind.Wait)]
        [DataMember(Name = "duration", Order = 51, EmitDefaultValue = false)] public double Duration;
        /// <summary>格挡成功后触发。Attacker 为来源，IncomingDirection 指向攻击者，IsHero、IsBasicAttack、IsDerived 表示英雄、普攻和派生标识，RawDamage 为原始伤害。</summary>
        [NodeField("格挡成功后触发，提供攻击者、攻击方向和原始伤害。", AbilityNodeKind.AddBlock, Port = true)]
        [DataMember(Name = "onBlock", Order = 72, EmitDefaultValue = false)] public int OnBlock;
        /// <summary>区域条件可读 AreaTarget 和 AreaCenter。格挡条件与 OnBlock 共用攻击参数，失败时保留格挡。</summary>
        [NodeField("成功时计入区域或消耗格挡。", AbilityNodeKind.CreateArea, AbilityNodeKind.AddBlock, Port = true)]
        [DataMember(Name = "condition", Order = 61, EmitDefaultValue = false)] public int Condition;
        [NodeField("阵营", AbilityNodeKind.CheckTeam, Choices = typeof(BattleTargetRelation))]
        [DataMember(Name = "team", Order = 62, EmitDefaultValue = false)] public string Team;
        /// <summary>单位成为区域成员。施法上下文、进入者 AreaTarget（Target）和 AreaCenter（Vector）。</summary>
        [NodeField("单位成为区域成员。", AbilityNodeKind.CreateArea, Port = true)]
        [DataMember(Name = "onEnter", Order = 52, EmitDefaultValue = false)] public int OnEnter;
        /// <summary>单位失去区域成员资格。施法上下文、离开者 AreaTarget（Target）和 AreaCenter（Vector）。</summary>
        [NodeField("单位失去区域成员资格。", AbilityNodeKind.CreateArea, Port = true)]
        [DataMember(Name = "onExit", Order = 53, EmitDefaultValue = false)] public int OnExit;
        [NodeField("伤害标签", AbilityNodeKind.Damage, Choices = typeof(DamageKind))]
        [DataMember(Name = "damageKind", Order = 54, EmitDefaultValue = false)] public string DamageKind;
        /// <summary>冲刺或引导开始。引导使用施法通用上下文。冲刺沿用前摇结束入口的上下文。</summary>
        [NodeField("冲刺或引导开始。", AbilityNodeKind.Dash, AbilityNodeKind.Channel, Port = true)]
        [DataMember(Name = "onStart", Order = 43, EmitDefaultValue = false)] public int OnStart;
        [NodeField("引导次数", AbilityNodeKind.Channel)]
        [DataMember(Name = "tickCount", Order = 45, EmitDefaultValue = false)] public int TickCount;
        /// <summary>引导正常结束。施法通用上下文，无 TickIndex。</summary>
        [NodeField("引导正常结束。", AbilityNodeKind.Channel, Port = true)]
        [DataMember(Name = "onComplete", Order = 46, EmitDefaultValue = false)] public int OnComplete;
        /// <summary>引导被中断。施法通用上下文，无 TickIndex。</summary>
        [NodeField("引导被中断。", AbilityNodeKind.Channel, Port = true)]
        [DataMember(Name = "onInterrupt", Order = 47, EmitDefaultValue = false)] public int OnInterrupt;
        [NodeField("发射点（默认施法者或弹道位置）", AbilityVariableType.Vector, AbilityNodeKind.CreateProjectile)]
        [DataMember(Name = "origin", Order = 65, EmitDefaultValue = false)] public string Origin;
        [NodeField("方向（默认施法方向或父弹道飞行方向）", AbilityVariableType.Vector, AbilityNodeKind.CreateProjectile)]
        [DataMember(Name = "direction", Order = 66, EmitDefaultValue = false)] public string Direction;
        [NodeField("发射数量（0 默认单发）", AbilityNodeKind.CreateProjectile)]
        [DataMember(Name = "count", Order = 67, EmitDefaultValue = false)] public int Count;
        [NodeField("散射总夹角（度）", AbilityNodeKind.CreateProjectile)]
        [DataMember(Name = "angleDegrees", Order = 68, EmitDefaultValue = false)] public int AngleDegrees;
        [NodeField("同批共享命中记录", AbilityNodeKind.CreateProjectile)]
        [DataMember(Name = "shareHits", Order = 69, EmitDefaultValue = false)] public bool ShareHits;
        [NodeField("弹道", AbilityNodeKind.CreateProjectile)]
        [DataMember(Name = "projectileId", Order = 17, EmitDefaultValue = false)] public int ProjectileId;
        [NodeField("区域", AbilityNodeKind.CreateArea)]
        [DataMember(Name = "areaId", Order = 18, EmitDefaultValue = false)] public int AreaId;
        [NodeField("循环上限", AbilityNodeKind.Loop)]
        [DataMember(Name = "limit", Order = 9, EmitDefaultValue = false)] public int Limit;
        [NodeField("位移速度 m/s", AbilityNodeKind.Dash)]
        [DataMember(Name = "speed", Order = 10, EmitDefaultValue = false)] public double Speed;
        [NodeField("伤害类型", AbilityNodeKind.Damage, Choices = typeof(BattleDamageType))]
        [DataMember(Name = "damageType", Order = 11, EmitDefaultValue = false)] public string DamageType;
        [NodeField("单次穿透", AbilityNodeKind.Damage)]
        [DataMember(Name = "penetration", Order = 12, EmitDefaultValue = false)] public int Penetration;
        /// <summary>弹道发射。弹道各入口均提供 Caster（Target）、Direction 和 TravelDirection（Vector）、IsReturning（Number）及本弹道输入和局部变量。</summary>
        [NodeField("弹道发射。", AbilityNodeKind.CreateProjectile, Port = true)]
        [DataMember(Name = "onLaunch", Order = 13, EmitDefaultValue = false)] public int OnLaunch;
        /// <summary>命中目标。冲刺、击退和弹道均提供 HitTarget（Target）。击退中 Owner 是被击退者。弹道另有 HitPosition（Vector）和 HitIndex（Number，从 0 开始），并保留弹道通用上下文。</summary>
        [NodeField("命中目标。", AbilityNodeKind.CreateProjectile, AbilityNodeKind.Dash, AbilityNodeKind.Knockback, Port = true)]
        [DataMember(Name = "onHit", Order = 14, EmitDefaultValue = false)] public int OnHit;
        /// <summary>弹道销毁或区域结束。弹道提供弹道通用上下文和 EndPosition（Vector）。区域提供施法上下文和 AreaCenter（Vector），无 AreaTarget。</summary>
        [NodeField("弹道销毁或区域结束。", AbilityNodeKind.CreateProjectile, AbilityNodeKind.CreateArea, Port = true)]
        [DataMember(Name = "onDestroy", Order = 15, EmitDefaultValue = false)] public int OnDestroy;
        [NodeField("周期间隔（秒）", AbilityNodeKind.Channel)]
        [DataMember(Name = "tickInterval", Order = 23, EmitDefaultValue = false)] public double TickInterval;
        /// <summary>引导每满一个间隔触发。施法通用上下文和 TickIndex（Number，从 1 开始）。</summary>
        [NodeField("引导满一个间隔后首次触发。最后一次触发后执行 OnComplete。", AbilityNodeKind.Channel, Port = true)]
        [DataMember(Name = "onTick", Order = 27, EmitDefaultValue = false)] public int OnTick;
        [NodeField("创建时按值传入", AbilityNodeKind.CreateProjectile, AbilityNodeKind.CreateBuff)]
        [DataMember(Name = "inputs", Order = 20, EmitDefaultValue = false)] public GraphInputConfig[] Inputs;
        [NodeField("每枚弹道的局部变量", AbilityNodeKind.CreateProjectile)]
        [DataMember(Name = "variables", Order = 21, EmitDefaultValue = false)] public AbilityVariableConfig[] Variables;
        [NodeField("表现绑定", AbilityNodeKind.Dash, AbilityNodeKind.Channel)]
        [DataMember(Name = "presentation", Order = 32, EmitDefaultValue = false)] public PresentationBindings Presentation;
        [NodeField("卡片摘要")]
        [DataMember(Name = "summary", Order = 16, EmitDefaultValue = false)] public string Summary;

        internal static AbilityNodeDefinition[] Build(AbilityNodeConfig[] nodes, Func<int, BuffGraphDefinition> resolve, SkillObjectDefinitions objects = null)
        {
            if (nodes == null || nodes.Length is 0 or > 128)
            {
                throw new InvalidDataException("节点图需要 1～128 个节点。");
            }
            var result = new AbilityNodeDefinition[nodes.Length];
            for (int i = 0; i < result.Length; ++i)
            {
                var n = nodes[i] ?? throw new InvalidDataException("节点不能为空。");
                bool createsProjectile = n.Type == nameof(AbilityNodeKind.CreateProjectile);
                bool createsArea = n.Type == nameof(AbilityNodeKind.CreateArea);
                ProjectileDefinition projectile = null;
                AreaDefinition area = null;
                if (createsProjectile ? objects == null || !objects.Projectiles.TryGetValue(n.ProjectileId, out projectile) : n.ProjectileId != 0)
                {
                    throw new InvalidDataException($"节点 {n.Id} 的弹道引用 {n.ProjectileId} 无效。");
                }
                if (createsArea ? objects == null || !objects.Areas.TryGetValue(n.AreaId, out area) : n.AreaId != 0)
                {
                    throw new InvalidDataException($"节点 {n.Id} 的区域引用 {n.AreaId} 无效。");
                }
                if ((createsProjectile || createsArea) && n.Presentation != null)
                {
                    throw new InvalidDataException($"节点 {n.Id} 的表现必须在独立配置中定义。");
                }
                if (!AbilityConfig.ValidNumber(n.Speed))
                {
                    throw new InvalidDataException($"节点 {n.Id} 的速度无效。");
                }
                if (!AbilityConfig.ValidNumber(n.LinkRange) || !AbilityConfig.ValidNumber(n.OverflowShieldRatio) || !AbilityConfig.ValidNumber(n.TickInterval) || !AbilityConfig.ValidNumber(n.Duration) || !AbilityConfig.ValidNumber(n.Radius) || !AbilityConfig.ValidNumber(n.MinInterval))
                {
                    throw new InvalidDataException($"节点 {n.Id} 的周期间隔、持续时间或查询半径无效。");
                }
                bool createsBuff = n.Type is nameof(AbilityNodeKind.CreateBuff) or nameof(AbilityNodeKind.CreateLink);
                bool lookup = n.Type is nameof(AbilityNodeKind.ReadBuff) or nameof(AbilityNodeKind.RemoveBuff);
                if ((createsBuff || lookup) ? n.BuffId <= 0 || n.Presentation != null || n.Variables != null : n.BuffId != 0)
                {
                    throw new InvalidDataException($"节点 {n.Id} 的 Buff 引用无效，局部变量和表现请在独立 Buff 中配置。");
                }
                var buff = createsBuff || lookup ? resolve(n.BuffId) : null;
                result[i] = new AbilityNodeDefinition(n.Id, n.Type, n.Children, n.Output, n.Source, n.Attribute, n.Expression,
                    n.Limit, (FixedPoint)n.Speed, n.DamageType, n.Penetration, n.OnLaunch, n.OnHit, n.OnDestroy,
                    AbilityVariableConfig.Build(n.Inputs), AbilityVariableConfig.Build(n.Variables),
                    projectile, area,
                    origin: n.Origin, direction: n.Direction, count: n.Count, angleDegrees: n.AngleDegrees, shareHits: n.ShareHits,
                    buff: createsBuff ? buff : null, linkRange: (FixedPoint)n.LinkRange, bonusExpression: n.BonusExpression, tickInterval: (FixedPoint)n.TickInterval, onTick: n.OnTick,
                    abilityId: n.AbilityId, slot: n.Slot, operation: n.Operation, key: n.Key,
                    shieldType: n.ShieldType, onBlock: n.OnBlock, onAbsorb: n.OnAbsorb, onBreak: n.OnBreak,
                    binding: n.LifetimeBinding == null ? default : BattleRulesConfig.Parse<BuffLifetimeBinding>(n.LifetimeBinding, "lifetimeBinding"),
                    distanceOutput: n.DistanceOutput, onApplied: n.OnApplied, onKill: n.OnKill, minInterval: (FixedPoint)n.MinInterval,
                    damageKind: n.DamageKind == null ? default : BattleRulesConfig.Parse<DamageKind>(n.DamageKind, "damageKind"),
                    lookupBuffId: lookup ? buff.Id : 0, caster: n.Caster,
                    center: n.Center, exclude: n.Exclude, radius: (FixedPoint)n.Radius,
                    summonId: n.SummonId, position: n.Position, maxCount: n.MaxCount, removeOnOwnerDeath: n.RemoveOnOwnerDeath,
                    attributeOverrides: n.AttributeOverrides == null ? null : Array.ConvertAll(n.AttributeOverrides, item =>
                        new AbilityVariableDefinition(item?.Attribute, AbilityVariableType.Number, item?.Expression)),
                    duration: (FixedPoint)n.Duration, condition: n.Condition, team: n.Team,
                    overflowShieldRatio: (FixedPoint)n.OverflowShieldRatio, overflowShieldCap: n.OverflowShieldCap,
                    onEnter: n.OnEnter, onExit: n.OnExit, onStart: n.OnStart,
                    tickCount: n.TickCount, onComplete: n.OnComplete, onInterrupt: n.OnInterrupt);
            }
            return result;
        }
    }
}
