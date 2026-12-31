using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>技能图入口均可读 Caster（Target，施法者）、Target1 和 Target2（Target，施法目标）、CastVector（Vector，瞄准方向或落点）及本次施法的局部变量。</summary>
    public enum AbilityCallback
    {
        /// <summary>创建技能实例时初始化。无额外参数。</summary>
        AbilityInitSeq,
        /// <summary>开始前摇。无额外参数。</summary>
        AbilityWindupStartSeq,
        /// <summary>前摇结束并成功提交。额外提供 ChargeSeconds（蓄力秒数）、ChargeRatio（蓄力比例）、InnerRadius（内半径），普攻还可读 AttackDamage（出手攻击力），均为 Number。</summary>
        AbilityWindupEndSeq,
        /// <summary>技能主体执行完毕，进入后摇。无额外参数。</summary>
        AbilityRecoveryStartSeq,
        /// <summary>后摇自然结束。无额外参数。</summary>
        AbilityRecoveryEndSeq,
        /// <summary>动作失败或中断。无额外参数。</summary>
        AbilityAbortSeq
    }

    public enum AbilityVariableType { Number, Vector, Target }

    public readonly struct AbilityVariableDefinition
    {
        public readonly string Name;
        public readonly AbilityVariableType Type;

        public readonly string Value;

        public AbilityVariableDefinition(string name, AbilityVariableType type, string value = null)
        {
            Name = name;
            Type = type;
            Value = value;
        }
    }

    public enum GraphScope
    {
        Ability, WindupEnd, Projectile, ProjectileHit, Buff, DashHit, ShieldAbsorb, ChannelTick,
        AreaCondition, AreaEnter, AreaExit, AreaDestroy, Settlement, DamageApplied, KillConfirmed,
        ProjectileSettlement, ProjectileDestroy, BlockCondition, Block, KnockbackHit
    }

    // 编辑器和编译器使用同一份属性表。Buff 回调参数单独按变量绑定。
    public readonly struct GraphProperty
    {
        public readonly string Name;
        public readonly AbilityVariableType Type;
        internal readonly Func<GraphContext, GraphValue> Read;

        private GraphProperty(string name, AbilityVariableType type, Func<GraphContext, GraphValue> read)
        {
            Name = name;
            Type = type;
            Read = read;
        }

        public static IEnumerable<GraphProperty> For(GraphScope scope, bool basicAttack = false)
        {
            yield return new GraphProperty("Caster", AbilityVariableType.Target, c => new GraphValue(c.Caster.Id));
            switch (scope)
            {
                case GraphScope.DamageApplied:
                case GraphScope.KillConfirmed:
                    yield return new GraphProperty("HitTarget", AbilityVariableType.Target, c => new GraphValue(c.Cast.DamageTarget));
                    goto case GraphScope.Ability;
                case GraphScope.AreaCondition:
                case GraphScope.AreaEnter:
                case GraphScope.AreaExit:
                    yield return new GraphProperty("AreaTarget", AbilityVariableType.Target, c => new GraphValue(c.Cast.AreaTarget));
                    goto case GraphScope.AreaDestroy;
                case GraphScope.AreaDestroy:
                    yield return new GraphProperty("AreaCenter", AbilityVariableType.Vector, c => new GraphValue(c.Cast.Area.State.Center));
                    goto case GraphScope.Ability;
                case GraphScope.Settlement:
                case GraphScope.Ability:
                case GraphScope.WindupEnd:
                case GraphScope.ChannelTick:
                case GraphScope.DashHit:
                    if (scope == GraphScope.ChannelTick)
                    {
                        yield return new GraphProperty("TickIndex", AbilityVariableType.Number, c => new GraphValue((FixedPoint)c.Cast.ChannelTicks));
                    }
                    if (scope == GraphScope.DashHit)
                    {
                        yield return new GraphProperty("HitTarget", AbilityVariableType.Target, c => new GraphValue(c.Cast.DashTarget));
                    }
                    if (scope == GraphScope.WindupEnd)
                    {
                        yield return new GraphProperty("ChargeSeconds", AbilityVariableType.Number,
                            c => new GraphValue(c.Cast.ChargeSeconds));
                        yield return new GraphProperty("ChargeRatio", AbilityVariableType.Number,
                            c => new GraphValue(c.Cast.Spec.Ability.InputTrigger == AbilityInputTrigger.Charge
                                ? c.Cast.Spec.Ability.ChargeRatio(c.Cast.ChargeSeconds) : FixedPoint.Zero));
                        yield return new GraphProperty("InnerRadius", AbilityVariableType.Number,
                            c => new GraphValue(c.Cast.Spec.Ability.Shape.InnerRadius));
                        yield return new GraphProperty("HalfAngleCos", AbilityVariableType.Number,
                            c => new GraphValue(c.Cast.Spec.Ability.Shape.HalfAngleCos));
                    }
                    if (basicAttack && scope is GraphScope.WindupEnd or GraphScope.DamageApplied)
                    {
                        yield return new GraphProperty("AttackDamage", AbilityVariableType.Number, c => new GraphValue(c.Cast.AttackDamage));
                    }
                    yield return new GraphProperty("Target1", AbilityVariableType.Target, c => new GraphValue(((AbilityContext)c).Target.EntityId));
                    yield return new GraphProperty("Target2", AbilityVariableType.Target, c => new GraphValue(((AbilityContext)c).Target.SecondEntityId));
                    yield return new GraphProperty("CastVector", AbilityVariableType.Vector, c => new GraphValue(((AbilityContext)c).Target.Vector));
                    break;
                case GraphScope.Projectile:
                case GraphScope.ProjectileDestroy:
                case GraphScope.ProjectileHit:
                case GraphScope.ProjectileSettlement:
                    yield return new GraphProperty("Direction", AbilityVariableType.Vector, c => new GraphValue(((ProjectileContext)c).Direction));
                    yield return new GraphProperty("IsReturning", AbilityVariableType.Number,
                        c => new GraphValue((FixedPoint)(((ProjectileContext)c).IsReturning ? 1 : 0)));
                    yield return new GraphProperty("TravelDirection", AbilityVariableType.Vector, c => new GraphValue(((ProjectileContext)c).TravelDirection));
                    if (scope == GraphScope.ProjectileDestroy)
                    {
                        yield return new GraphProperty("EndPosition", AbilityVariableType.Vector, c => new GraphValue(((ProjectileContext)c).EndPosition));
                    }
                    if (scope is GraphScope.Projectile or GraphScope.ProjectileDestroy)
                    {
                        break;
                    }
                    yield return new GraphProperty("HitTarget", AbilityVariableType.Target, c => new GraphValue(((ProjectileContext)c).HitTarget));
                    yield return new GraphProperty("HitPosition", AbilityVariableType.Vector, c => new GraphValue(((ProjectileContext)c).HitPosition));
                    yield return new GraphProperty("HitIndex", AbilityVariableType.Number, c => new GraphValue((FixedPoint)((ProjectileContext)c).HitIndex));
                    break;
                default:
                    yield return new GraphProperty("Owner", AbilityVariableType.Target, c => new GraphValue(((BuffContext)c).Owner));
                    yield return new GraphProperty("StackCount", AbilityVariableType.Number, c => new GraphValue((FixedPoint)((BuffContext)c).StackCount));
                    break;
            }
        }
    }

    // 加载时绑定读写函数。可写目标只有当前图和显式指定的 OwnerAbility 局部变量。
    internal sealed class GraphSlots
    {
        private readonly Dictionary<string, (AbilityVariableType Type, Action<GraphContext, GraphValue> Write, Func<GraphContext, GraphValue> Read)> _slots =
            new(StringComparer.Ordinal);
        internal readonly GraphScope Scope;
        internal readonly BuffCallback? Callback;
        internal readonly bool BasicAttack;
        internal readonly int ParameterCount;
        private readonly AbilityVariableDefinition[] _variables, _inputs, _ownerVariables;

        private readonly HashSet<(string Name, AbilityVariableType Type)> _ownerReferences, _overrideReferences;

        internal GraphSlots WithScope(GraphScope scope) => new(scope, _variables, _inputs, _ownerVariables,
            ownerReferences: _ownerReferences, overrideReferences: _overrideReferences);

        internal GraphSlots(GraphScope scope, AbilityVariableDefinition[] variables, AbilityVariableDefinition[] inputs,
            AbilityVariableDefinition[] ownerVariables = null, bool basicAttack = false,
            HashSet<(string Name, AbilityVariableType Type)> ownerReferences = null,
            HashSet<(string Name, AbilityVariableType Type)> overrideReferences = null,
            BuffCallback? callback = null)
        {
            Scope = scope;
            Callback = callback;
            BasicAttack = basicAttack;
            _variables = variables;
            _inputs = inputs;
            _ownerVariables = ownerVariables;
            _ownerReferences = ownerReferences;
            _overrideReferences = overrideReferences;
            if (variables.Length + inputs.Length > 64)
            {
                throw new InvalidDataException("输入和局部变量总数不能超过 64。");
            }
            foreach (var property in GraphProperty.For(scope, basicAttack))
            {
                _slots.Add(property.Name, (property.Type, null, property.Read));
            }
            var parameters = BuffGraphDefinition.Parameters(callback, scope);
            ParameterCount = parameters.Length;
            for (int i = 0; i < parameters.Length; ++i)
            {
                int index = variables.Length + i;
                var parameter = parameters[i];
                Action<GraphContext, GraphValue> writer = BuffGraphDefinition.IsWritable(callback, parameter.Name)
                    ? (c, value) => c.Write(index, value) : null;
                _slots.Add(parameter.Name, (parameter.Type, writer, c => c.Variables[index]));
                _slots.Add("Variables." + parameter.Name, _slots[parameter.Name]);
            }
            for (int i = 0; i < variables.Length; ++i)
            {
                Bind(variables[i], i, false);
            }
            for (int i = 0; i < inputs.Length; ++i)
            {
                Bind(inputs[i], i, true);
            }
            if (ownerVariables == null)
            {
                return;
            }
            for (int i = 0; i < ownerVariables.Length; ++i)
            {
                int index = i;
                var variable = ownerVariables[i];
                _slots.Add("OwnerAbility." + variable.Name, (variable.Type,
                    (c, value) => c.Cast.Write(index, value),
                    c => c.Cast.Variables[index]));
            }
        }

        private void Bind(AbilityVariableDefinition variable, int index, bool input)
        {
            string name = variable.Name;
            if (string.IsNullOrEmpty(name) || name.Length > 32 || char.IsDigit(name[0]) || _slots.ContainsKey(name) ||
                name is "Input" or "OverrideBuff" or "Variables" or "OwnerAbility" or "NearestEnemy" or "NearestAlly" or "HitTarget" or "HitIndex"
                    or "HitPosition" or "TravelDirection" or "EndPosition" or "TickIndex" or "RemoveReason")
            {
                throw new InvalidDataException($"变量「{name}」无效、重名或占用内置名称。");
            }
            foreach (char ch in name)
            {
                if (!(char.IsLetterOrDigit(ch) || ch == '_'))
                {
                    throw new InvalidDataException($"变量「{name}」包含非法字符。");
                }
            }
            if (!Enum.IsDefined(typeof(AbilityVariableType), variable.Type))
            {
                throw new InvalidDataException($"变量「{name}」类型无效。");
            }
            Func<GraphContext, GraphValue> read = input ? c => c.Input[index] : c => c.Variables[index];
            Action<GraphContext, GraphValue> write = input ? null : (c, value) => c.Write(index, value);
            _slots.Add(name, (variable.Type, write, read));
            _slots.Add((input ? "Input." : "Variables.") + name, _slots[name]);
        }

        internal Func<GraphContext, GraphValue> Read(string name, AbilityVariableType type)
        {
            if (name == null || !_slots.TryGetValue(name, out var slot))
            {
                const string grant = "OverrideBuff.Input.";
                if (_overrideReferences != null && name?.StartsWith(grant, StringComparison.Ordinal) == true)
                {
                    string input = name.Substring(grant.Length);
                    _overrideReferences.Add((input, type));
                    slot = (type, null, c => c.Cast.OverrideInputs[c.Cast.OverrideInputs.Index(input)]);
                    _slots.Add(name, slot);
                    return slot.Read;
                }
                // 独立 Buff 可由不同技能创建。先记录用到的原施法变量，再逐个校验所有调用方的声明。
                const string prefix = "OwnerAbility.";
                if (_ownerReferences == null || name?.StartsWith(prefix, StringComparison.Ordinal) != true)
                {
                    throw new InvalidDataException($"{Scope} 中没有可读的 {type}「{name}」。");
                }
                string key = name.Substring(prefix.Length);
                _ownerReferences.Add((key, type));
                slot = (type, (c, value) => c.Cast.Write(c.Cast.Variables.Index(key), value),
                    c => c.Cast.Variables[c.Cast.Variables.Index(key)]);
                _slots.Add(name, slot);
            }
            if (slot.Type != type)
            {
                throw new InvalidDataException($"「{name}」为 {slot.Type}，此处需要 {type}。");
            }
            return slot.Read;
        }

        internal Action<GraphContext, GraphValue> Output(string name, AbilityVariableType type)
        {
            if (Callback == BuffCallback.BeforeBasicAttackResultSeq && name?.StartsWith("OwnerAbility.", StringComparison.Ordinal) == true)
                throw new InvalidDataException("普攻结算前只能写入本地变量、BaseDamageMultiplier 和 BonusDamage。");
            Read(name, type);
            return _slots[name].Write ?? throw new InvalidDataException($"「{name}」只读，请写入 variables。");
        }
    }

    public enum AbilityNodeKind
    {
        Sequence, Selector, Parallel, Branch, Loop, Condition,
        Set, GetTarget, ReadAttribute, ReadPosition, VectorLength, CreateProjectile, Damage, CreateBuff, ForEachEnemyInCircle,
        Dash, ResetAttack, AddAbilityOverride, RemoveSelf, AddModifier, RemoveModifier, RemoveAbilityOverride,
        AddShield, Channel, ReadBuff, RemoveBuff, CreateArea, ForEachEnemyInSector, Heal, ResetCooldown, Blink, SpawnUnit, Wait, CheckTeam, Cleanse, CreateLink, AddBlock, Knockback
    }

    public enum BuffAttribute { StackCount }
    public enum BuffLifetimeBinding { None, Action, Area, Toggle, Ability }
    public enum DamageKind { Direct, Periodic, Derived }
    public enum ProjectileType { Linear, Tracking, Returning }
    public enum AbilityTargetSource { NearestEnemy, NearestAlly }

    /// <summary>节点只保存执行参数。坐标和编辑器选择不参与对局摘要。</summary>
    public sealed class AbilityNodeDefinition
    {
        internal readonly int Id, Limit, Penetration, OnLaunch, OnHit, OnDestroy;
        internal readonly AbilityNodeKind Kind;
        internal readonly FixedPoint Speed, TickInterval;
        internal readonly BuffGraphDefinition Buff;
        internal readonly int AbilityId;
        internal readonly AbilitySlot Slot;
        internal readonly ProjectileDefinition Projectile;
        internal readonly string Origin, Direction;
        internal readonly int Count, AngleDegrees;
        internal readonly bool ShareHits;
        internal readonly AreaDefinition Area;
        internal readonly int[] Children;
        internal readonly AbilityVariableDefinition[] Inputs, Variables;
        internal readonly string Output, Source, Attribute, Expression, DamageType, BonusExpression;
        internal readonly string Operation, Key, ShieldType;
        internal readonly int OnAbsorb, OnBreak, OnBlock, OnStart, OnTick, TickCount, OnComplete, OnInterrupt;
        internal readonly BuffLifetimeBinding Binding;
        internal readonly DamageKind DamageKind;
        internal readonly int LookupBuffId, Condition, OnEnter, OnExit;
        internal readonly BattleTargetRelation Team;
        internal readonly FixedPoint OverflowShieldRatio;
        internal readonly int OverflowShieldCap;
        internal readonly string Center, Exclude, Caster;
        internal readonly FixedPoint Radius, Duration, MinInterval, LinkRange;
        internal readonly int OnApplied, OnKill;
        internal readonly int SummonId, MaxCount;
        internal readonly bool RemoveOnOwnerDeath;
        internal readonly string Position;
        internal readonly AbilityVariableDefinition[] AttributeOverrides;
        internal readonly string DistanceOutput;

        internal static T Parse<T>(string text) where T : struct, Enum
        {
            if (!Enum.TryParse<T>(text, out var value) || Enum.GetName(typeof(T), value) != text)
            {
                throw new InvalidDataException($"未知的 {typeof(T).Name} 值「{text}」。");
            }
            return value;
        }

        public AbilityNodeDefinition(int id, string type, int[] children, string output, string source, string attribute,
            string expression, int limit, FixedPoint speed, string damageType, int penetration, int onLaunch, int onHit, int onDestroy,
            AbilityVariableDefinition[] inputs = null, AbilityVariableDefinition[] variables = null,
            ProjectileDefinition projectile = null, AreaDefinition area = null,
            BuffGraphDefinition buff = null, FixedPoint tickInterval = default, int onTick = 0,
            int abilityId = 0, string operation = null, string key = null,
            string shieldType = null, int onAbsorb = 0, int onBreak = 0, BuffLifetimeBinding binding = default, int onStart = 0,
            int tickCount = 0, int onComplete = 0, int onInterrupt = 0,
            int lookupBuffId = 0, string caster = null, string center = null, string exclude = null, FixedPoint radius = default,
            FixedPoint duration = default, int onEnter = 0, int onExit = 0, DamageKind damageKind = default,
            int onApplied = 0, int onKill = 0, FixedPoint minInterval = default, string distanceOutput = null, string slot = null,
            int summonId = 0, string position = null, int maxCount = 0, bool removeOnOwnerDeath = false, AbilityVariableDefinition[] attributeOverrides = null,
            int condition = 0, string team = null, FixedPoint overflowShieldRatio = default, int overflowShieldCap = 0,
            string origin = null, string direction = null, int count = 0, int angleDegrees = 0, bool shareHits = false, FixedPoint linkRange = default,
            string bonusExpression = null, int onBlock = 0)
        {
            Id = id;
            Kind = Parse<AbilityNodeKind>(type);
            BonusExpression = bonusExpression;
            if (bonusExpression != null && Kind != AbilityNodeKind.Damage) throw new InvalidDataException("附伤表达式仅适用于伤害节点。");
            if (Kind != AbilityNodeKind.AddShield && (shieldType != null || onAbsorb != 0 || onBreak != 0)
                || Kind is not (AbilityNodeKind.Dash or AbilityNodeKind.Channel) && onStart != 0
                || (Kind is AbilityNodeKind.CreateBuff or AbilityNodeKind.CreateLink) != (buff != null)
                || (Kind == AbilityNodeKind.CreateLink ? linkRange <= 0 || binding != BuffLifetimeBinding.None : linkRange != 0)
                || binding == BuffLifetimeBinding.Ability || buff?.Passive == true
                || binding != BuffLifetimeBinding.None && (buff == null || buff.MergeSameSource)
                || binding == BuffLifetimeBinding.Area && buff.TickCount > 0
                || (Kind is AbilityNodeKind.ReadBuff or AbilityNodeKind.RemoveBuff) != (lookupBuffId > 0)
                || lookupBuffId == 0 && caster != null
                || Kind != AbilityNodeKind.Damage && (damageKind != DamageKind.Direct || onApplied != 0 || onKill != 0)
                || (Kind != AbilityNodeKind.ResetCooldown && minInterval != 0) || minInterval < 0
                || Kind is not (AbilityNodeKind.ForEachEnemyInSector or AbilityNodeKind.ForEachEnemyInCircle) && distanceOutput != null
                || Kind != AbilityNodeKind.CreateArea && (onEnter != 0 || onExit != 0)
                || Kind is not (AbilityNodeKind.AddBlock or AbilityNodeKind.CreateArea) && condition != 0
                || Kind != AbilityNodeKind.AddBlock && onBlock != 0
                || (Kind == AbilityNodeKind.CheckTeam) != (team != null)
                || (Kind == AbilityNodeKind.CreateProjectile) != (projectile != null)
                || (Kind == AbilityNodeKind.CreateArea) != (area != null)
                || Kind is not (AbilityNodeKind.SpawnUnit or AbilityNodeKind.Wait or AbilityNodeKind.Heal) && duration != 0
                || (overflowShieldRatio != 0 || overflowShieldCap != 0 || Kind == AbilityNodeKind.Heal && duration != 0) &&
                    (Kind != AbilityNodeKind.Heal || overflowShieldRatio <= 0 || overflowShieldRatio > 1 || overflowShieldCap <= 0 || duration <= 0)
                || Kind != AbilityNodeKind.Loop && limit != 0
                || Kind != AbilityNodeKind.Dash && speed != 0
                || Kind != AbilityNodeKind.SpawnUnit && (summonId != 0 || maxCount != 0 || position != null || removeOnOwnerDeath || attributeOverrides != null)
                || Kind is not (AbilityNodeKind.ForEachEnemyInCircle or AbilityNodeKind.ForEachEnemyInSector) &&
                    (center != null || radius != 0 || exclude != null && projectile == null)
                || projectile == null && (origin != null || direction != null || count != 0 || angleDegrees != 0 || shareHits)
                || count < 0 || count > BattleProjectileSystem.MaxPerUnit || angleDegrees < 0 || angleDegrees > 360
                || count <= 1 && (angleDegrees != 0 || shareHits)
                || projectile != null && projectile.Type != ProjectileType.Linear && (count > 1 || exclude != null)
                || projectile?.Type == ProjectileType.Tracking && direction != null)
            {
                throw new InvalidDataException($"节点 {id} 的参数或引用与类型 {Kind} 不匹配。");
            }
            Buff = buff;
            ShieldType = shieldType;
            OnBlock = onBlock;
            OnAbsorb = onAbsorb;
            OnBreak = onBreak;
            if (Kind != AbilityNodeKind.Channel && (tickInterval != 0 || onTick != 0 || tickCount != 0 ||
                onComplete != 0 || onInterrupt != 0))
            {
                throw new InvalidDataException($"节点 {id} 不支持引导配置。");
            }
            OnStart = onStart;
            OnTick = onTick;
            TickCount = tickCount;
            OnComplete = onComplete;
            OnInterrupt = onInterrupt;
            Binding = binding;
            DamageKind = damageKind;
            LookupBuffId = lookupBuffId;
            Caster = caster;
            Center = center;
            Exclude = exclude;
            Radius = radius;
            LinkRange = linkRange;
            Duration = duration;
            OnApplied = onApplied;
            OnKill = onKill;
            MinInterval = minInterval;
            SummonId = summonId;
            MaxCount = maxCount;
            Position = position;
            RemoveOnOwnerDeath = removeOnOwnerDeath;
            AttributeOverrides = attributeOverrides ?? Array.Empty<AbilityVariableDefinition>();
            DistanceOutput = distanceOutput;
            OverflowShieldRatio = overflowShieldRatio;
            OverflowShieldCap = overflowShieldCap;
            Condition = condition;
            if (team != null) Team = Parse<BattleTargetRelation>(team);
            OnEnter = onEnter;
            OnExit = onExit;
            Children = children == null ? Array.Empty<int>() : (int[])children.Clone();
            Output = output;
            Source = source;
            Attribute = attribute;
            Operation = operation;
            Key = string.IsNullOrWhiteSpace(key) ? null : key.Trim();
            if (Kind == AbilityNodeKind.RemoveModifier)
            {
                if (Key == null || Operation != null || Attribute != null || expression != null)
                {
                    throw new InvalidDataException($"节点 {id} 的 RemoveModifier 需要非空 key，无需 attribute、operation 或 expression。");
                }
            }
            else if (Kind != AbilityNodeKind.AddModifier && (Operation != null || Key != null))
            {
                throw new InvalidDataException($"节点 {id} 不支持属性修正配置。");
            }
            Expression = expression;
            Limit = limit;
            Speed = speed;
            AbilityId = abilityId;
            if (Kind is AbilityNodeKind.AddAbilityOverride or AbilityNodeKind.RemoveAbilityOverride)
            {
                Slot = Parse<AbilitySlot>(slot);
            }
            else if (slot != null)
            {
                throw new InvalidDataException($"节点 {id} 不支持技能槽位。");
            }
            if (Kind == AbilityNodeKind.AddAbilityOverride ? abilityId <= 0 : abilityId != 0)
            {
                throw new InvalidDataException($"节点 {id} 的技能覆盖配置无效。");
            }
            TickInterval = tickInterval;
            Projectile = projectile;
            Origin = origin;
            Direction = direction;
            Count = Math.Max(1, count);
            AngleDegrees = angleDegrees;
            ShareHits = shareHits;
            Area = area;
            DamageType = damageType;
            Penetration = penetration;
            OnLaunch = onLaunch;
            OnHit = onHit;
            OnDestroy = onDestroy;
            Inputs = inputs == null ? Array.Empty<AbilityVariableDefinition>() : (AbilityVariableDefinition[])inputs.Clone();
            Variables = variables == null ? Array.Empty<AbilityVariableDefinition>() : (AbilityVariableDefinition[])variables.Clone();
        }
    }

    public sealed class AbilityGraphDefinition : GraphDefinition
    {
        public AbilityGraphDefinition(AbilityVariableDefinition[] variables, int[][] sequences, AbilityNodeDefinition[] nodes,
            AbilityTargetType targetType, BasicAttackType? attackType = null)
            : base(variables, Array.Empty<AbilityVariableDefinition>(), sequences, nodes, targetType, false, attackType) { }

    }

    /// <summary>Buff 图各入口均可读 Caster（Target，施加者）、Owner（Target，持有者）、StackCount（Number，当前层数）、输入和局部变量。额外参数只在本次回调中可读。枚举顺序对应 BuffGraphConfig 的序列。</summary>
    public enum BuffCallback
    {
        /// <summary>新实例登记后执行一次，StackCount 为 1。无额外参数。</summary>
        BuffCreateSeq,
        /// <summary>首次施加和每次同源合并后执行，包括满层重施。StackCount 是施加后的层数。无额外参数。</summary>
        BuffApplySeq,
        /// <summary>层数变化后触发。PreviousStackCount（Number）是旧层数，StackCount 是新层数。</summary>
        BuffStackChangedSeq,
        /// <summary>每个周期到达时触发。TickIndex（Number）是从 1 开始的周期序号。</summary>
        BuffTickSeq,
        /// <summary>实例移除时触发。RemoveReason（Number）是 BuffRemoveReason 枚举值，StackCount 为移除前的层数。</summary>
        BuffRemoveSeq,
        /// <summary>普攻出手后、进入后摇前触发，不等待命中。AttackTarget（Target）是攻击目标，AttackDamage（Number）是出手攻击力。仅本击使用当前 Buff 授予的普攻时 IsOverride（Number）为 1，否则为 0。</summary>
        BuffBasicAttackRecoveryStartSeq,
        /// <summary>推行中撞墙时触发。Owner 指向被推者。无额外参数。</summary>
        BuffWallHitSeq,
        /// <summary>普攻伤害结算完成后触发，所有参数只读。BaseDamage、BaseDamageMultiplier、BonusDamage 分别为基础伤害、最终倍率和附伤。HitTarget（Target）是命中目标。RawDamage、HealthLost、ShieldAbsorbed（均为 Number）分别是原始伤害、实际扣血、护盾吸收量。全额吸收仍触发。</summary>
        AfterBasicAttackResultSeq,
        /// <summary>持有者提交技能后、执行效果前触发。AbilityId（Number）是本次技能 ID。仅使用当前 Buff 授予的技能时 IsOverride（Number）为 1，否则为 0。</summary>
        BuffAbilityCommitSeq,
        /// <summary>持有者受伤结算后触发，包含护盾全额吸收。Attacker（Target）是伤害来源，HealthLost（Number）是实际扣血。周期或派生伤害的 IsDirect（Number）为 0，其他伤害为 1。</summary>
        OnDamageTakenSeq,
        /// <summary>有效普攻通过免疫、格挡后，在减伤前执行。HitTarget、BaseDamage 只读，BaseDamageMultiplier 和 BonusDamage 可读写，从上一份被动的结果继续计算。</summary>
        BeforeBasicAttackResultSeq,
        /// <summary>持有者确定死亡后、清理 Buff 前触发一次。灵幡复起和召唤物撤离不触发。
        /// Killer（Target）为致死来源，可能无效。NewStackCount（Number）初始为当前层数，
        /// 可写入正整数，回调成功后按 SetStacks 规则生效。未改层数时不触发 OnStackChanged。</summary>
        OnOwnerDeathSeq
    }

    public sealed class BuffGraphDefinition : GraphDefinition
    {
        // 声明顺序和 BuffGraph 对应入口的实参一致。编译期按名称绑定，执行时直接读变量下标。
        private static readonly AbilityVariableDefinition[] StackChanged = { new("PreviousStackCount", AbilityVariableType.Number) };
        private static readonly AbilityVariableDefinition[] TickParameters = { new("TickIndex", AbilityVariableType.Number) };
        private static readonly AbilityVariableDefinition[] Removed = { new("RemoveReason", AbilityVariableType.Number) };
        private static readonly AbilityVariableDefinition[] AbilityCommit =
        {
            new("IsOverride", AbilityVariableType.Number), new("AbilityId", AbilityVariableType.Number)
        };
        private static readonly AbilityVariableDefinition[] DamageTaken =
        {
            new("Attacker", AbilityVariableType.Target), new("HealthLost", AbilityVariableType.Number), new("IsDirect", AbilityVariableType.Number)
        };
        private static readonly AbilityVariableDefinition[] OwnerDeath =
        {
            new("Killer", AbilityVariableType.Target), new("NewStackCount", AbilityVariableType.Number)
        };
        private static readonly AbilityVariableDefinition[] BeforeAttack =
        {
            new("HitTarget", AbilityVariableType.Target), new("BaseDamage", AbilityVariableType.Number),
            new("BaseDamageMultiplier", AbilityVariableType.Number), new("BonusDamage", AbilityVariableType.Number)
        };

        public static bool IsWritable(BuffCallback? callback, string name) =>
            callback == BuffCallback.BeforeBasicAttackResultSeq && name is "BaseDamageMultiplier" or "BonusDamage" ||
            callback == BuffCallback.OnOwnerDeathSeq && name == "NewStackCount";

        private static readonly AbilityVariableDefinition[] AttackHit =
        {
            new("HitTarget", AbilityVariableType.Target), new("RawDamage", AbilityVariableType.Number),
            new("HealthLost", AbilityVariableType.Number), new("ShieldAbsorbed", AbilityVariableType.Number),
            new("BaseDamage", AbilityVariableType.Number), new("BaseDamageMultiplier", AbilityVariableType.Number), new("BonusDamage", AbilityVariableType.Number)
        };
        private static readonly AbilityVariableDefinition[] AttackRecovery =
        {
            new("IsOverride", AbilityVariableType.Number), new("AttackTarget", AbilityVariableType.Target), new("AttackDamage", AbilityVariableType.Number)
        };
        internal static readonly AbilityVariableDefinition[] BlockParameters =
        {
            new("Attacker", AbilityVariableType.Target), new("IncomingDirection", AbilityVariableType.Vector),
            new("IsBasicAttack", AbilityVariableType.Number), new("IsDerived", AbilityVariableType.Number),
            new("RawDamage", AbilityVariableType.Number), new("IsHero", AbilityVariableType.Number)
        };
        internal static readonly AbilityVariableDefinition[] KnockbackHit = { new("HitTarget", AbilityVariableType.Target) };
        internal static readonly AbilityVariableDefinition[] ShieldAbsorb =
        {
            new("Attacker", AbilityVariableType.Target), new("IncomingDirection", AbilityVariableType.Vector),
            new("AbsorbedDamage", AbilityVariableType.Number), new("IsBasicAttack", AbilityVariableType.Number), new("IsDerived", AbilityVariableType.Number)
        };

        internal static AbilityVariableDefinition[] Parameters(BuffCallback? callback, GraphScope scope = GraphScope.Buff) =>
            scope is GraphScope.BlockCondition or GraphScope.Block ? BlockParameters :
            scope == GraphScope.KnockbackHit ? KnockbackHit :
            scope == GraphScope.ShieldAbsorb ? ShieldAbsorb : callback switch
            {
                BuffCallback.BuffStackChangedSeq => StackChanged,
                BuffCallback.BuffTickSeq => TickParameters,
                BuffCallback.BuffRemoveSeq => Removed,
                BuffCallback.BuffAbilityCommitSeq => AbilityCommit,
                BuffCallback.OnDamageTakenSeq => DamageTaken,
                BuffCallback.OnOwnerDeathSeq => OwnerDeath,
                BuffCallback.BeforeBasicAttackResultSeq => BeforeAttack,
            BuffCallback.AfterBasicAttackResultSeq => AttackHit,
                BuffCallback.BuffBasicAttackRecoveryStartSeq => AttackRecovery,
                _ => Array.Empty<AbilityVariableDefinition>()
            };

        public static IReadOnlyList<AbilityVariableDefinition> CallbackVariables(BuffCallback? callback, GraphScope scope) =>
            Parameters(callback, scope);

        public int Id { get; }
        internal readonly GraphValue[] Defaults;
        internal readonly FixedPoint Duration, TickInterval;
        public bool MergeSameSource { get; }
        public bool Passive { get; }
        internal readonly int MaxStacks, TickCount;
        public BattleTagContainer Tags { get; }
        // 从 Tags 编译一次。一个 Buff 实例只参与一次控制仲裁。
        public BattleTag? ControlTag { get; }
        internal bool ScalesWithTenacity =>
            ControlTag == BattleTags.State_Control_Root || ControlTag == BattleTags.State_Control_Silence ||
            ControlTag == BattleTags.State_Control_Disarm || ControlTag == BattleTags.State_Control_Stun ||
            ControlTag == BattleTags.State_Control_Taunt || ControlTag == BattleTags.State_Control_Fear ||
            ControlTag == BattleTags.State_Control_Sleep || ControlTag == BattleTags.State_Control_Charm;

        public BuffGraphDefinition(AbilityVariableDefinition[] variables, AbilityVariableDefinition[] inputs,
            int[][] sequences, AbilityNodeDefinition[] nodes, int id, FixedPoint duration, FixedPoint tickInterval,
            bool mergeSameSource = false, string[] tags = null, int maxStacks = 1, int tickCount = 0, bool passive = false)
            : base(variables, inputs, sequences, nodes, default, true)
        {
            Id = id;
            Defaults = new GraphValue[inputs.Length];
            for (int i = 0; i < inputs.Length; ++i)
            {
                var p = inputs[i];
                if (p.Value == null)
                {
                    continue;
                }
                FixedPoint Number(string text)
                {
                    if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var value) || Math.Round(value, 4) != value ||
                        value < long.MinValue / 10000m || value > long.MaxValue / 10000m)
                    {
                        throw new InvalidDataException($"参数 {p.Name} 的默认数值无效，最多四位小数。");
                    }
                    return (FixedPoint)value;
                }
                Defaults[i] = p.Type switch
                {
                    AbilityVariableType.Number => new GraphValue(Number(p.Value)),
                    AbilityVariableType.Vector when p.Value.Split(',') is { Length: 2 } xy =>
                        new GraphValue(new FixedVector2(Number(xy[0].Trim()), Number(xy[1].Trim()))),
                    AbilityVariableType.Target when p.Value is "Caster" or "Owner" => default,
                    _ => throw new InvalidDataException($"参数 {p.Name} 的默认值无效，向量使用 x,y，目标使用 Caster 或 Owner。")
                };
            }
            MaxStacks = maxStacks;
            TickCount = tickCount;
            if (maxStacks < 1 || maxStacks > 1 && !mergeSameSource || tickCount < 0 ||
                tickCount > 0 && (duration != 0 || tickInterval <= 0 || tickInterval.Raw > int.MaxValue / tickCount))
            {
                throw new InvalidDataException("叠层需要同源合并。按跳数结束时只填周期间隔和次数，且总时长不能越界。");
            }
            Duration = tickCount > 0 ? tickInterval * tickCount : duration;
            TickInterval = tickInterval;
            MergeSameSource = mergeSameSource;
            Tags = BattleTagContainer.Parse(tags, BattleTags.State);
            for (int i = 0; i < Tags.Count; i++)
            {
                var tag = Tags[i];
                if (!tag.Matches(BattleTags.State_Control)) continue;
                if (!BattleStatusRule.IsControl(tag))
                {
                    throw new InvalidDataException($"请使用具体的控制标签，当前为 {tag}。");
                }
                if (ControlTag.HasValue)
                {
                    throw new InvalidDataException($"同一个 Buff 不能同时配置 {ControlTag} 和 {tag}。");
                }
                ControlTag = tag;
            }
            if (ControlTag == BattleTags.State_Control_Fear &&
                !Array.Exists(inputs, p => p.Name == "Origin" && p.Type == AbilityVariableType.Vector))
            {
                throw new InvalidDataException("恐惧需要向量输入 Origin 作为恐惧来源。");
            }
            if (HasKnockback && (ControlTag != BattleTags.State_Control_Knockback || mergeSameSource || tickCount != 0 ||
                !HasCallback(BuffCallback.BuffCreateSeq) || Sequence(BuffCallback.BuffCreateSeq)[0] is not KnockbackNode))
            {
                throw new InvalidDataException("独立击退要求 State.Control.Knockback、固定时长、独立实例，并以 Knockback 开始 OnCreate。");
            }
            if (HasCallback(BuffCallback.BuffWallHitSeq) && ControlTag != BattleTags.State_Control_Knockback)
            {
                throw new InvalidDataException("只有 Knockback 可以配置 OnWallHit。");
            }
            Passive = passive;
            if (passive && (duration != 0 || tickCount != 0 || tickInterval != 0 || mergeSameSource ||
                inputs.Length != 0 || ControlTag.HasValue || Tags.HasTag(BattleTags.State_Dispellable) || UsesOwnerAbility))
            {
                throw new InvalidDataException("技能被动必须独立于施法，不能配置时长、周期、输入、合并、控制或净化。");
            }
            if (id <= 0 || !passive && Duration <= 0 || TickCount > 0 && ScalesWithTenacity || (HasCallback(BuffCallback.BuffTickSeq)
                ? tickInterval < FixedPoint.FromRatio(1, BattleInstance.FrameRate) : tickInterval != 0))
            {
                throw new InvalidDataException("Buff 需要正持续时间或跳数。OnTick 的间隔至少为一帧，受韧性影响的控制不能按跳数结束。");
            }
        }
    }

    public abstract class GraphDefinition
    {
        private readonly GraphNode[][] _sequences;
        internal int ParameterCount { get; private set; }
        private readonly int _settlementStart = -1;
        private readonly HashSet<(string Name, AbilityVariableType Type)> _ownerReferences, _overrideReferences;
        internal readonly AbilityVariableDefinition[] Variables, Inputs;
        private readonly AbilityNodeDefinition[] _nodes;
        internal int RuntimeCount { get; private set; }
        public bool CanSuspend => RuntimeCount != 0;
        public bool HasWait { get; private set; }
        internal bool StartsWithDash { get; }
        internal bool PredictDashRecovery { get; }
        internal DashNode Dash { get; private set; }
        internal ChannelNode Channel { get; private set; }
        public bool HasChannel => Channel != null;
        public bool HasCircle { get; private set; }
        public bool HasSector { get; private set; }
        public bool HasAttackHeal { get; private set; }
        internal bool HasBlock { get; private set; }
        internal bool HasKnockback { get; private set; }
        public bool UsesKnockback { get; private set; }
        public bool NeedsRadius { get; private set; }
        public bool HasBlink { get; private set; }
        internal List<int> PlacementSummonIds { get; private set; }
        public bool HasDash => Dash != null;
        public bool HasDashHit => Dash?.OnHit != null;
        public FixedPoint HoldDuration { get; private set; }
        public int ToggleBuffId { get; private set; }

        // 手动驱动的事件图没有施法对象或已登记的 Buff 实例。
        internal bool UsesOwnerAbility => _ownerReferences.Count != 0;

        internal void ValidateStandalone()
        {
            foreach (var reference in _ownerReferences)
            {
                throw new InvalidDataException($"独立调用不能访问 OwnerAbility.{reference.Name}。");
            }
            foreach (var node in _nodes)
            {
                if (node.Kind is AbilityNodeKind.CreateBuff or AbilityNodeKind.AddAbilityOverride or AbilityNodeKind.RemoveAbilityOverride
                    or AbilityNodeKind.AddModifier or AbilityNodeKind.RemoveModifier or AbilityNodeKind.RemoveSelf or AbilityNodeKind.AddShield or AbilityNodeKind.AddBlock or AbilityNodeKind.Knockback)
                {
                    throw new InvalidDataException($"{node.Kind} 需要由 CreateBuff 管理的实例。");
                }
            }
        }

        internal GraphNode[] Sequence(BuffCallback entry) => _sequences[(int)entry];
        internal bool HasCallback(BuffCallback entry) => Sequence(entry).Length != 0;

        internal AbilityNodeDefinition FindBuff(int id)
        {
            foreach (var node in _nodes)
            {
                if (node.Buff == null)
                {
                    continue;
                }
                if (node.Buff.Id == id)
                {
                    return node;
                }
                var nested = node.Buff.FindBuff(id);
                if (nested != null)
                {
                    return nested;
                }
            }
            return null;
        }

        public void ValidateOverrideInputs(BuffGraphDefinition grant)
        {
            foreach (var reference in _overrideReferences)
            {
                if (grant == null || !Array.Exists(grant.Inputs, input => input.Name == reference.Name && input.Type == reference.Type))
                {
                    throw new InvalidDataException($"技能需要来源 Buff 声明 {reference.Type} 输入 OverrideBuff.Input.{reference.Name}。");
                }
            }
        }

        internal bool Grants(AbilitySlot slot, int abilityId)
        {
            foreach (var node in _nodes)
            {
                if (node.Kind == AbilityNodeKind.AddAbilityOverride && node.Slot == slot && node.AbilityId == abilityId)
                {
                    return true;
                }
            }
            return false;
        }

        internal IEnumerable<(AbilitySlot Slot, int AbilityId)> OverrideKeys()
        {
            foreach (var node in _nodes)
            {
                if (node.Kind == AbilityNodeKind.AddAbilityOverride)
                {
                    yield return (node.Slot, node.AbilityId);
                }
                if (node.Buff != null)
                {
                    foreach (var id in node.Buff.OverrideKeys())
                    {
                        yield return id;
                    }
                }
            }
        }

        private readonly Dictionary<int, ProjectileDefinition> _projectiles;
        private readonly Dictionary<int, AreaDefinition> _areas;

        public ProjectileDefinition GetProjectile(int definitionId) =>
            _projectiles != null && _projectiles.TryGetValue(definitionId, out var value) ? value : null;

        internal AreaDefinition GetArea(int definitionId) =>
            _areas != null && _areas.TryGetValue(definitionId, out var value) ? value : null;

        internal bool Invoke(int entry, GraphContext context)
        {
            var nodes = _sequences[entry];
            return GraphNode.Run(nodes, context, 0, nodes.Length);
        }

        // 当前入口和组合节点遵循同样的顺序语义。到达结算边界后只提交一次同步尾段。
        internal NodeStatus Tick(AbilityContext context, ref int cursor)
        {
            var nodes = _sequences[(int)AbilityCallback.AbilityWindupEndSeq];
            while (cursor < nodes.Length)
            {
                if (cursor == _settlementStart)
                {
                    context.Battle.GetSystem<BattleSettlementSystem>().Enqueue(nodes, context, cursor);
                    cursor = nodes.Length;
                    break;
                }
                var result = nodes[cursor].Tick(context);
                if (result != NodeStatus.Success) return result;
                ++cursor;
            }
            return NodeStatus.Success;
        }

        internal void Abort(AbilityContext context, int cursor) =>
            _sequences[(int)AbilityCallback.AbilityWindupEndSeq][cursor].Abort(context);

        internal GraphDefinition(AbilityVariableDefinition[] variables, AbilityVariableDefinition[] inputs,
            int[][] sequences, AbilityNodeDefinition[] nodes, AbilityTargetType targetType, bool buff,
            BasicAttackType? attackType = null)
        {
            if (buff)
            {
                _ownerReferences = new HashSet<(string, AbilityVariableType)>();
            }
            else
            {
                _overrideReferences = new HashSet<(string, AbilityVariableType)>();
            }
            Variables = (AbilityVariableDefinition[])variables.Clone();
            Inputs = (AbilityVariableDefinition[])inputs.Clone();
            _nodes = (AbilityNodeDefinition[])nodes.Clone();
            var byId = new Dictionary<int, AbilityNodeDefinition>();
            bool tracking = false;
            foreach (var data in _nodes)
            {
                if (data.Id <= 0 || byId.ContainsKey(data.Id))
                {
                    throw new InvalidDataException($"节点 ID {data.Id} 无效或重复。");
                }
                byId.Add(data.Id, data);
                if (data.Projectile != null)
                {
                    if (attackType.HasValue && data.Projectile.Type != ProjectileType.Tracking)
                        throw new InvalidDataException("普攻只能发射追踪弹。");
                    _projectiles ??= new Dictionary<int, ProjectileDefinition>();
                    _projectiles[data.Projectile.Id] = data.Projectile;
                }
                if (data.Area != null)
                {
                    _areas ??= new Dictionary<int, AreaDefinition>();
                    _areas[data.Area.Id] = data.Area;
                }
                if (data.Kind == AbilityNodeKind.CreateLink && targetType != AbilityTargetType.EnemyPair)
                    throw new InvalidDataException("CreateLink 需要双目标技能。");
                if (data.Kind == AbilityNodeKind.Blink)
                {
                    if (buff || attackType.HasValue || targetType is not (AbilityTargetType.Point or AbilityTargetType.Self))
                    {
                        throw new InvalidDataException("闪现需要主动落点或自身技能。");
                    }
                    HasBlink = true;
                }
                if (data.Kind == AbilityNodeKind.CreateProjectile && data.Projectile.Type == ProjectileType.Tracking)
                {
                    if (targetType != AbilityTargetType.Enemy ||
                        attackType.HasValue && (attackType != BasicAttackType.Ranged || data.Projectile.BounceRadius != 0))
                    {
                        throw new InvalidDataException("Tracking 需要远程普攻或 Enemy 单体技能，只有技能可弹射。");
                    }
                    tracking = true;
                }
                if (data.Buff != null)
                {
                    UsesKnockback |= data.Buff.HasKnockback;
                    HasAttackHeal |= data.Buff.HasCallback(BuffCallback.AfterBasicAttackResultSeq);
                    foreach (var reference in data.Buff._ownerReferences)
                    {
                        if (buff)
                        {
                            _ownerReferences.Add(reference);
                        }
                        else if (!Array.Exists(Variables, v => v.Name == reference.Name && v.Type == reference.Type))
                        {
                            throw new InvalidDataException($"Buff {data.Buff.Id} 需要技能声明 {reference.Type} 变量 OwnerAbility.{reference.Name}。");
                        }
                    }
                }
                if (attackType.HasValue && data.Kind == AbilityNodeKind.ResetAttack)
                {
                    throw new InvalidDataException("普攻不能自行重置攻击间隔。");
                }
                if (data.Kind != AbilityNodeKind.CreateProjectile &&
                    (data.OnLaunch != 0 || data.OnHit != 0 && data.Kind is not (AbilityNodeKind.Dash or AbilityNodeKind.Knockback) ||
                     data.OnDestroy != 0 && data.Kind != AbilityNodeKind.CreateArea))
                {
                    throw new InvalidDataException($"节点 {data.Id} 不支持弹道事件。");
                }
                if (data.Kind is not (AbilityNodeKind.CreateProjectile or AbilityNodeKind.CreateBuff) &&
                    (data.Inputs.Length > 0 || data.Variables.Length > 0))
                {
                    throw new InvalidDataException($"节点 {data.Id} 不支持输入和局部变量。");
                }
            }
            if (attackType == BasicAttackType.Ranged && !tracking)
            {
                throw new InvalidDataException("远程普攻需要 Tracking 弹道节点。");
            }
            if (!buff && sequences[(int)AbilityCallback.AbilityWindupEndSeq] is not { Length: > 0 })
            {
                throw new InvalidDataException("请在 AbilityGraphConfig 的 AbilityWindupEndSeq 序列中连接技能效果。");
            }
            var order = new Dictionary<int, int>();
            var stack = new HashSet<int>();
            int budget = 0;
            int projectileCount = 0;

            // 同一段配置可由不同创建节点复用。每条入口按自己的可见变量编译，不能串用另一条入口的槽位。
            GraphNode Link(int id, GraphSlots slots, int multiplier, bool allowRunning = false)
            {
                if (!byId.TryGetValue(id, out var data))
                {
                    throw new InvalidDataException($"找不到节点 {id}。");
                }
                if (!stack.Add(id))
                {
                    throw new InvalidDataException($"节点 {id} 形成环，请使用 Loop。");
                }
                if (!order.ContainsKey(id)) order.Add(id, order.Count + 1);
                ParameterCount = Math.Max(ParameterCount, slots.ParameterCount);
                budget += multiplier;
                if (budget > 512 || stack.Count > 32)
                {
                    throw new InvalidDataException("图超过 512 次访问或 32 层深度。");
                }
                if (data.Binding == BuffLifetimeBinding.Area)
                {
                    foreach (int ancestor in stack)
                    {
                        if (byId[ancestor].Area?.DestroyOnEnter == true)
                            throw new InvalidDataException("一次性区域不能创建与区域同寿命的 Buff。");
                    }
                }
                if (slots.Callback == BuffCallback.BeforeBasicAttackResultSeq && data.Kind is not
                    (AbilityNodeKind.Sequence or AbilityNodeKind.Selector or AbilityNodeKind.Parallel or AbilityNodeKind.Branch
                    or AbilityNodeKind.Condition or AbilityNodeKind.Set or AbilityNodeKind.ReadBuff or AbilityNodeKind.ReadAttribute
                    or AbilityNodeKind.ReadPosition or AbilityNodeKind.VectorLength))
                {
                    throw new InvalidDataException("普攻结算前只能读取、判断和计算数值。");
                }
                if (slots.Scope is GraphScope.AreaCondition or GraphScope.BlockCondition && data.Kind is not
                    (AbilityNodeKind.CheckTeam or AbilityNodeKind.Condition or AbilityNodeKind.Sequence or AbilityNodeKind.Selector
                    or AbilityNodeKind.Parallel or AbilityNodeKind.Branch or AbilityNodeKind.ReadAttribute or AbilityNodeKind.ReadPosition or AbilityNodeKind.VectorLength))
                {
                    throw new InvalidDataException("Condition 端点只能组合判断与读取节点。");
                }
                GraphNode node;
                try { node = GraphNode.Create(data, slots, targetType == AbilityTargetType.Direction); }
                catch (InvalidDataException ex) { throw new InvalidDataException($"节点 {id} ({data.Kind})：{ex.Message}", ex); }
                if (node is DamageNode damage && (data.OnApplied != 0 || data.OnKill != 0))
                {
                    if (slots.Scope is not (GraphScope.WindupEnd or GraphScope.Settlement) || data.DamageKind != DamageKind.Direct)
                    {
                        throw new InvalidDataException("伤害事件需要施法提交时的直接伤害。");
                    }
                    if (data.OnApplied != 0)
                    {
                        damage.OnApplied = Link(data.OnApplied, new GraphSlots(GraphScope.DamageApplied, Variables, Inputs, basicAttack: attackType.HasValue), multiplier);
                    }
                    if (data.OnKill != 0)
                    {
                        damage.OnKill = Link(data.OnKill, slots.WithScope(GraphScope.KillConfirmed), multiplier);
                    }
                }
                if (data.Kind == AbilityNodeKind.ForEachEnemyInSector)
                {
                    if (targetType != AbilityTargetType.Direction)
                    {
                        throw new InvalidDataException("扇形攻击需要方向输入。");
                    }
                    HasSector = true;
                }
                else if (node is CircleNode)
                {
                    if (data.Center == null && targetType is not (AbilityTargetType.Point or AbilityTargetType.Self))
                    {
                        throw new InvalidDataException("非落点或自身技能需要指定查询圆心。");
                    }
                    HasCircle = true;
                    NeedsRadius |= data.Radius == 0 && slots.Scope is not (GraphScope.AreaDestroy or GraphScope.AreaEnter);
                }
                if (slots.Scope == GraphScope.KillConfirmed && node is not ResetCooldownNode)
                {
                    throw new InvalidDataException("击杀确认后仅允许重置冷却。");
                }
                if (node is SpawnUnitNode)
                {
                    if (targetType != AbilityTargetType.Point) throw new InvalidDataException("召唤单位需要落点技能。");
                    if (data.Position == "CastVector")
                    {
                        (PlacementSummonIds ??= new List<int>()).Add(data.SummonId);
                    }
                }
                if (node is CreateAreaNode area)
                {
                    if (targetType is not (AbilityTargetType.Point or AbilityTargetType.Self) || data.OnEnter == 0 && data.OnDestroy == 0)
                    {
                        throw new InvalidDataException("CreateArea 需要自身或落点目标，并连接 OnEnter 或 OnDestroy。");
                    }
                    HasCircle = true;
                    if (data.Area.DestroyOnEnter && (data.OnEnter == 0 || data.OnExit != 0))
                    {
                        throw new InvalidDataException("首次进入后销毁的区域需要 OnEnter，不能连接 OnExit。");
                    }
                    if (data.Area.ReviveDelay > 0 && data.OnEnter == 0)
                        throw new InvalidDataException("复起区域需要 OnEnter 维护成员。");
                    if (data.Condition != 0)
                    {
                        if (data.OnEnter == 0) throw new InvalidDataException("区域 Condition 需要 OnEnter。");
                        area.Condition = Link(data.Condition, slots.WithScope(GraphScope.AreaCondition), multiplier * BattleSeat.Capacity);
                    }
                    area.OnEnter = data.OnEnter == 0 ? null : Link(data.OnEnter, slots.WithScope(GraphScope.AreaEnter),
                        data.Area.DestroyOnEnter ? multiplier : multiplier * BattleSeat.Capacity);
                    if (data.OnExit != 0)
                    {
                        area.OnExit = Link(data.OnExit, slots.WithScope(GraphScope.AreaExit), multiplier * BattleSeat.Capacity);
                    }
                    if (data.OnDestroy != 0)
                    {
                        area.OnDestroy = Link(data.OnDestroy, slots.WithScope(GraphScope.AreaDestroy), multiplier);
                    }
                }
                if (node is ChannelNode channel)
                {
                    if (Channel != null || Dash != null)
                        throw new InvalidDataException("同一技能只支持一个引导或冲刺节点，可用 Loop 重复执行。");
                    Channel = channel;
                    var lifecycle = slots.WithScope(GraphScope.Ability);
                    channel.OnStart = data.OnStart == 0 ? null : Link(data.OnStart, lifecycle, multiplier);
                    channel.OnTick = Link(data.OnTick, slots.WithScope(GraphScope.ChannelTick), multiplier);
                    channel.OnComplete = data.OnComplete == 0 ? null : Link(data.OnComplete, lifecycle, multiplier);
                    channel.OnInterrupt = data.OnInterrupt == 0 ? null : Link(data.OnInterrupt, lifecycle, multiplier);
                }
                if (node is DashNode charge)
                {
                    if (Channel != null || Dash != null)
                        throw new InvalidDataException("同一技能只支持一个引导或冲刺节点，可用 Loop 重复执行。");
                    Dash = charge;
                    if (data.OnStart != 0)
                    {
                        charge.OnStart = Link(data.OnStart, slots, multiplier);
                    }
                    if (data.OnHit != 0)
                    {
                        charge.OnHit = Link(data.OnHit, slots.WithScope(GraphScope.DashHit), multiplier);
                    }
                }
                if (node is AddBlockNode block)
                {
                    if (HasBlock) throw new InvalidDataException("一个 Buff 只能注册一次格挡。");
                    HasBlock = true;
                    if (data.Condition != 0)
                        block.Condition = new[] { Link(data.Condition, slots.WithScope(GraphScope.BlockCondition), multiplier) };
                    if (data.OnBlock != 0)
                        block.OnBlock = new[] { Link(data.OnBlock, slots.WithScope(GraphScope.Block), multiplier) };
                }
                if (node is KnockbackNode knockback)
                {
                    if (HasKnockback) throw new InvalidDataException("一个 Buff 只能创建一条击退轨迹。");
                    HasKnockback = true;
                    if (data.OnHit != 0)
                        knockback.OnHit = new[] { Link(data.OnHit, slots.WithScope(GraphScope.KnockbackHit), multiplier * BattleSeat.Capacity) };
                }
                if (node is AddShieldNode shield)
                {
                    if (data.OnAbsorb != 0)
                    {
                        shield.OnAbsorb = new[] { Link(data.OnAbsorb, slots.WithScope(GraphScope.ShieldAbsorb), multiplier) };
                    }
                    if (data.OnBreak != 0)
                    {
                        shield.OnBreak = new[] { Link(data.OnBreak, slots.WithScope(GraphScope.Buff), multiplier) };
                    }
                }
                if (node is CreateProjectileNode launch)
                {
                    // 子弹道可以挂效果，但不能再生成下一层弹道。
                    int depth = 0;
                    foreach (int ancestor in stack)
                    {
                        if (byId[ancestor].Projectile != null && ++depth > 2)
                            throw new InvalidDataException("弹道最多分裂一次。");
                    }
                    int shots = multiplier * data.Count;
                    projectileCount += shots;
                    if (projectileCount > BattleProjectileSystem.MaxPerUnit)
                        throw new InvalidDataException("单次施法的弹道数量超过单位上限。");
                    var projectile = new GraphSlots(GraphScope.Projectile, data.Variables, data.Inputs, Variables);
                    if (data.OnLaunch != 0)
                    {
                        launch.OnLaunch = Link(data.OnLaunch, projectile, shots);
                    }
                    if (data.OnDestroy != 0)
                    {
                        launch.OnDestroy = Link(data.OnDestroy, projectile.WithScope(GraphScope.ProjectileDestroy), shots);
                    }
                    if (data.OnHit != 0)
                    {
                        launch.SettleHit = NeedsSettlement(data.OnHit);
                        var scope = launch.SettleHit ? GraphScope.ProjectileSettlement : GraphScope.ProjectileHit;
                        int contacts = Math.Max(1, data.Projectile.Limit) * (data.Projectile.Type == ProjectileType.Returning ? 2 : 1);
                        launch.OnHit = Link(data.OnHit, new GraphSlots(scope, data.Variables, data.Inputs, Variables, basicAttack: attackType.HasValue), shots * contacts);
                    }
                }
                int repeats = node is LoopNode ? data.Limit : node is CircleNode ? BattleSeat.Capacity : 1;
                for (int i = 0; i < node.Children.Length; ++i)
                {
                    node.Children[i] = Link(data.Children[i], slots, multiplier * repeats,
                        allowRunning && node is (SequenceNode or SelectorNode or ParallelNode or BranchNode or LoopNode));
                }
                if (node is StatefulNode flow && (node is WaitNode or DashNode or ChannelNode ||
                    Array.Exists(node.Children, child => child.CanSuspend)))
                {
                    if (!allowRunning)
                        throw new InvalidDataException($"节点 {id} 不能在普攻、事件回调或结算队列中挂起。");
                    flow.RuntimeIndex = RuntimeCount++;
                    HasWait |= node is WaitNode;
                }
                stack.Remove(id);
                return node;
            }

            // 只沿同步子节点查找，事件端口各有独立的执行时机。包含读写的分支必须整体进入结算队列。
            var settlement = new Dictionary<int, bool>();
            bool NeedsSettlement(int id)
            {
                if (settlement.TryGetValue(id, out bool required))
                {
                    return required;
                }
                if (!byId.TryGetValue(id, out var data))
                {
                    return false;
                }
                // 先标记访问，环路由 Link 报错。共享子图要为每个弹道入口复用同一结论。
                settlement[id] = false;
                return settlement[id] = data.Kind is AbilityNodeKind.ReadBuff or AbilityNodeKind.RemoveBuff or AbilityNodeKind.Cleanse or AbilityNodeKind.CreateLink ||
                    !attackType.HasValue && data.Kind == AbilityNodeKind.ReadAttribute && data.Source == "Target1" &&
                    data.Attribute is nameof(BattleAttributeId.Health) or nameof(BattleAttributeId.MaxHealth) ||
                    Array.Exists(data.Children, NeedsSettlement);
            }

            var defaults = new GraphSlots(buff ? GraphScope.Buff : GraphScope.Ability, Variables, Inputs, ownerReferences: _ownerReferences,
                overrideReferences: _overrideReferences);
            _sequences = new GraphNode[sequences.Length][];
            for (int i = 0; i < sequences.Length; ++i)
            {
                var scope = buff ? GraphScope.Buff : (AbilityCallback)i switch
                {
                    AbilityCallback.AbilityWindupEndSeq => GraphScope.WindupEnd,
                    _ => GraphScope.Ability
                };
                var ids = sequences[i];
                if (ids == null || ids.Length == 0)
                {
                    _sequences[i] = Array.Empty<GraphNode>();
                    continue;
                }
                BuffCallback? callback = buff ? (BuffCallback)i : null;
                var slots = !buff && scope == defaults.Scope ? defaults : new GraphSlots(scope, Variables, Inputs,
                    basicAttack: attackType.HasValue, ownerReferences: _ownerReferences,
                    overrideReferences: _overrideReferences, callback: callback);
                var sequence = _sequences[i] = new GraphNode[ids.Length];
                for (int j = 0; j < ids.Length; ++j)
                {
                    if (slots.Scope == GraphScope.WindupEnd && NeedsSettlement(ids[j]))
                    {
                        if (attackType.HasValue)
                        {
                            throw new InvalidDataException("Buff 读取和移除需要主动技能的前摇结束入口。");
                        }
                        _settlementStart = j;
                        slots = slots.WithScope(GraphScope.Settlement);
                    }
                    sequence[j] = Link(ids[j], slots, 1, slots.Scope == GraphScope.WindupEnd && !attackType.HasValue);
                }
            }
            if (!buff)
            {
                var commit = _sequences[(int)AbilityCallback.AbilityWindupEndSeq];
                StartsWithDash = commit[0] is DashNode;
                PredictDashRecovery = StartsWithDash && commit.Length == 1;
                if (commit[0] is CreateBuffNode hold &&
                    hold.Data.Binding == BuffLifetimeBinding.Action && hold.Data.Source == "Caster")
                {
                    if (attackType.HasValue || HasDash || HasChannel) throw new InvalidDataException("按住不能与普攻、引导或冲刺共用动作。");
                    HoldDuration = hold.Data.Buff.Duration;
                    commit[0] = new HoldNode(hold) { RuntimeIndex = RuntimeCount++ };
                }
            }
            if (Array.Exists(_nodes, node => node.Binding == BuffLifetimeBinding.Toggle))
            {
                if (buff || attackType.HasValue || targetType != AbilityTargetType.Self || nodes.Length != 1 ||
                    _sequences[(int)AbilityCallback.AbilityWindupEndSeq] is not { Length: 1 } toggle ||
                    toggle[0] is not CreateBuffNode create || create.Data.Source != "Caster" ||
                    create.Data.Buff.ControlTag.HasValue || create.Data.Buff.TickCount != 0 ||
                    create.Data.Buff.Duration < FixedPoint.FromRatio(1, BattleInstance.FrameRate))
                {
                    throw new InvalidDataException("开关只允许提交一个绑定自身的非控制 Buff，持续时间为续费间隔。");
                }
                ToggleBuffId = create.Data.Buff.Id;
            }
            if (order.Count != nodes.Length)
            {
                throw new InvalidDataException("存在未连接到入口的节点。");
            }

            // 按入口、端口和子节点的访问顺序编号，编辑器重排或重编号不改变对战配置摘要。
            Array.Sort(_nodes, (a, b) => order[a.Id].CompareTo(order[b.Id]));
            ulong hash = 14695981039346656037UL;
            BuildHash(value => hash = unchecked((hash ^ (ulong)value) * 1099511628211UL), order);
            _compiledHash = unchecked((long)hash);
        }

        private readonly long _compiledHash;

        internal void Hash(Action<long> add) => add(_compiledHash);

        private void BuildHash(Action<long> add, Dictionary<int, int> order)
        {
            int Edge(int id) => id == 0 ? 0 : order[id];
            void Text(string s)
            {
                add(s?.Length ?? 0);
                if (s != null)
                {
                    foreach (char c in s)
                    {
                        add(c);
                    }
                }
            }
            void Declarations(AbilityVariableDefinition[] declarations)
            {
                add(declarations.Length);
                foreach (var variable in declarations)
                {
                    Text(variable.Name);
                    add((int)variable.Type);
                    Text(variable.Value);
                }
            }
            Declarations(Variables);
            Declarations(Inputs);
            foreach (var sequence in _sequences)
            {
                add(sequence.Length);
                foreach (var node in sequence)
                {
                    add(Edge(node.Data.Id));
                }
            }
            add(_nodes.Length);
            foreach (var n in _nodes)
            {
                add((int)n.Kind);
                add(n.Children.Length);
                foreach (int child in n.Children)
                {
                    add(Edge(child));
                }
                Text(n.Output);
                Text(n.Source);
                Text(n.Attribute);
                Text(n.Expression);
                Text(n.BonusExpression);
                Text(n.DamageType);
                if (n.Projectile is ProjectileDefinition shot)
                {
                    add(shot.Id);
                    add((int)shot.Type);
                    add(shot.Speed.Raw);
                    add(shot.Range.Raw);
                    add(shot.Width.Raw);
                    add(shot.BounceRadius.Raw);
                    add(shot.Limit);
                    Text(n.Origin);
                    Text(n.Direction);
                    add(n.Count);
                    add(n.AngleDegrees);
                    add(n.ShareHits ? 1 : 0);
                }
                if (n.Area is AreaDefinition area)
                {
                    add(area.Id);
                    add(area.Radius.Raw);
                    add(area.Duration.Raw);
                    add(area.ActivationDelay.Raw);
                    add(area.DestroyOnEnter ? 1 : 0);
                    add(area.MaxCount);
                    add(area.ReviveDelay.Raw);
                    add(area.ReviveHealthRatio.Raw);
                }
                add(n.Speed.Raw);
                add(n.Limit);
                add(n.Penetration);
                add(Edge(n.OnLaunch));
                add(Edge(n.OnHit));
                add(Edge(n.OnDestroy));
                add(Edge(n.OnStart));
                if (n.Kind == AbilityNodeKind.Channel)
                {
                    add(n.TickInterval.Raw);
                    add(n.TickCount);
                    add(Edge(n.OnTick));
                    add(Edge(n.OnComplete));
                    add(Edge(n.OnInterrupt));
                }
                add(Edge(n.OnAbsorb));
                add(Edge(n.OnBreak));
                Text(n.ShieldType);
                add((int)n.Binding);
                add((int)n.DamageKind);
                add(n.LookupBuffId);
                Text(n.Caster);
                Text(n.Center);
                Text(n.Exclude);
                add(n.Radius.Raw);
                if (n.Kind == AbilityNodeKind.CreateLink) add(n.LinkRange.Raw);
                add(n.Duration.Raw);
                if (n.Kind == AbilityNodeKind.Heal)
                {
                    add(n.OverflowShieldRatio.Raw);
                    add(n.OverflowShieldCap);
                }
                if (n.Kind == AbilityNodeKind.SpawnUnit)
                {
                    add(n.SummonId);
                    add(n.MaxCount);
                    add(n.RemoveOnOwnerDeath ? 1 : 0);
                    Text(n.Position);
                    Declarations(n.AttributeOverrides);
                }
                add(Edge(n.OnApplied));
                add(Edge(n.OnKill));
                add(n.MinInterval.Raw);
                Text(n.DistanceOutput);
                if (n.Kind == AbilityNodeKind.CheckTeam) add((int)n.Team);
                if (n.Area != null || n.Kind == AbilityNodeKind.AddBlock) add(Edge(n.Condition));
                if (n.Kind == AbilityNodeKind.AddBlock) add(Edge(n.OnBlock));
                add(Edge(n.OnEnter));
                add(Edge(n.OnExit));
                if (n.Buff is BuffGraphDefinition buff)
                {
                    add(buff.Id);
                    add(buff.Tags.Count);
                    for (int j = 0; j < buff.Tags.Count; ++j)
                    {
                        Text(buff.Tags[j].Name);
                    }
                    add(buff.MergeSameSource ? 1 : 0);
                    add(buff.Duration.Raw);
                    add(buff.TickInterval.Raw);
                    add(buff.MaxStacks);
                    add(buff.TickCount);
                    buff.Hash(add);
                }
                if (n.Kind == AbilityNodeKind.AddAbilityOverride)
                {
                    add(n.AbilityId);
                }
                if (n.Kind is AbilityNodeKind.AddAbilityOverride or AbilityNodeKind.RemoveAbilityOverride)
                {
                    add((int)n.Slot);
                }
                if (n.Kind == AbilityNodeKind.AddModifier)
                {
                    Text(n.Operation);
                }
                if (n.Kind is AbilityNodeKind.AddModifier or AbilityNodeKind.RemoveModifier)
                {
                    Text(n.Key);
                }
                Declarations(n.Inputs);
                Declarations(n.Variables);
            }
        }
    }
}
