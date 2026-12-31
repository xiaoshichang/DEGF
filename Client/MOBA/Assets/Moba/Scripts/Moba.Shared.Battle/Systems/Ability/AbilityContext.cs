using System;
using FixedNumerics;

namespace Moba.Battle
{
    public readonly struct GraphValue
    {
        public readonly AbilityVariableType Type;
        public readonly FixedPoint Number;
        public readonly FixedVector2 Vector;
        public readonly BattleEntityId Target;

        public GraphValue(FixedPoint number) : this() { Type = AbilityVariableType.Number; Number = number; }
        public GraphValue(FixedVector2 vector) : this() { Type = AbilityVariableType.Vector; Vector = vector; }
        public GraphValue(BattleEntityId target) : this() { Type = AbilityVariableType.Target; Target = target; }

        internal GraphValue(AbilityVariableType type) : this() => Type = type;
    }

    // 对外提供只读视图。回调参数临时追加在局部变量之后。
    public readonly struct GraphVariables
    {
        private readonly AbilityVariableDefinition[] _definitions;
        private readonly GraphValue[] _values;
        private readonly AbilityVariableDefinition[] _parameters;

        public int Count => _definitions.Length + _parameters.Length;
        public AbilityVariableDefinition Definition(int index) =>
            index < _definitions.Length ? _definitions[index] : _parameters[index - _definitions.Length];
        public GraphValue this[int index] => _values[index];

        internal int Index(string name)
        {
            for (int i = 0; i < Count; ++i)
            {
                if (Definition(i).Name == name)
                {
                    return i;
                }
            }
            throw new InvalidOperationException($"未找到已绑定的变量 {name}。");
        }

        internal GraphVariables(AbilityVariableDefinition[] definitions, GraphValue[] values, AbilityVariableDefinition[] parameters = null)
        {
            _definitions = definitions;
            _values = values;
            _parameters = parameters ?? Array.Empty<AbilityVariableDefinition>();
        }

        internal Span<GraphValue> Arguments => _values.AsSpan(_definitions.Length, _parameters.Length);

        internal GraphVariables WithParameters(AbilityVariableDefinition[] parameters) => new(_definitions, _values, parameters);
    }

    public abstract class GraphContext
    {
        private readonly GraphValue[] _locals;
        public BattleUnit Caster { get; }
        public BattleInstance Battle { get; }
        public BattleEffectContext Origin { get; internal set; }
        public GraphVariables Input { get; }
        public GraphVariables Variables { get; internal set; }

        internal GraphContext(BattleInstance battle, BattleUnit caster, BattleEffectContext origin, AbilityVariableDefinition[] variables,
            AbilityVariableDefinition[] inputs, GraphValue[] values, int parameterCount = 0)
        {
            Caster = caster;
            Battle = battle;
            Origin = origin;
            Input = new GraphVariables(inputs, values);
            int capacity = variables.Length + parameterCount;
            _locals = capacity == 0 ? Array.Empty<GraphValue>() : new GraphValue[capacity];
            for (int i = 0; i < variables.Length; ++i)
            {
                _locals[i] = new GraphValue(variables[i].Type);
            }
            Variables = new GraphVariables(variables, _locals);
        }

        internal void Write(int index, GraphValue value) => _locals[index] = value;

        internal bool Resolve(BattleEntityId id, out BattleUnit unit)
        {
            Battle.GetSystem<BattleEntitySystem>().TryGetEntity(id, out var entity);
            unit = entity as BattleUnit;
            return unit != null;
        }

        internal abstract AbilityContext Cast { get; }
        internal abstract FixedPoint SearchRange { get; }

        internal BattleEntityId Nearest(BattleTargetRelation relation)
        {
            var query = new BattleTargetQuery(Caster.Id, Caster.Transform.Position, SearchRange, relation);
            Battle.GetSystem<BattleTargetingSystem>().TryFindTarget(query, out var id);
            return id;
        }

        internal static FixedPoint Read(BattleEntityAttributeComponent a, BattleAttributeId id) => id switch
        {
            BattleAttributeId.Health => a.Health.CurrentValue,
            BattleAttributeId.MaxHealth => a.MaxHealth.CurrentValue,
            BattleAttributeId.Mana => a.Mana.CurrentValue,
            BattleAttributeId.MaxMana => a.MaxMana.CurrentValue,
            BattleAttributeId.AttackDamage => a.AttackDamage.CurrentValue,
            BattleAttributeId.AbilityPower => a.AbilityPower.CurrentValue,
            BattleAttributeId.Armor => a.Armor.CurrentValue,
            BattleAttributeId.MagicResist => a.MagicResist.CurrentValue,
            BattleAttributeId.MoveSpeed => a.MoveSpeed.CurrentValue,
            BattleAttributeId.AttackRange => a.AttackRange.CurrentValue,
            BattleAttributeId.AttackIntervalSeconds => a.AttackIntervalSeconds.CurrentValue,
            BattleAttributeId.AttackWindupSeconds => a.AttackWindupSeconds.CurrentValue,
            BattleAttributeId.CollisionRadius => a.CollisionRadius.CurrentValue,
            BattleAttributeId.AttackSpeedBonus => a.AttackSpeedBonus.CurrentValue,
            BattleAttributeId.Tenacity => a.Tenacity.CurrentValue,
            BattleAttributeId.HealingReceivedMultiplier => a.HealingReceivedMultiplier.CurrentValue,
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };
    }

    public sealed class AbilityContext : GraphContext
    {
        internal AbilityInstance Instance { get; set; }
        // 仅在普攻出手时采样一次，伤害公式由本次实际技能的节点图决定。
        public FixedPoint AttackDamage { get; internal set; }
        internal FixedVector2 DashEnd { get; set; }
        internal BattleEntityId DashTarget, DamageTarget;
        internal int ChannelTicks;
        internal BattleArea Area;
        internal BattleEntityId AreaTarget;
        internal BuffInstance Push;
        internal readonly GraphVariables OverrideInputs;
        public AbilitySpec Spec { get; }
        public BattleTarget Target { get; internal set; }
        public FixedPoint ChargeSeconds { get; internal set; }
        internal override AbilityContext Cast => this;
        internal override FixedPoint SearchRange => Spec.CastRange;

        internal AbilityContext(BattleUnit caster, AbilitySpec spec, BattleTarget target)
            : base(caster.Battle, caster, default, spec.Ability.Graph.Variables, spec.Ability.Graph.Inputs, Array.Empty<GraphValue>())
        {
            Spec = spec;
            Target = target;
            // 提交回调可能消费来源 Buff，施法保留起手时的只读输入。
            OverrideInputs = spec.OverrideBuff?.Context.Input ?? default;
        }
    }

    // 每枚弹道独占输入快照和局部变量。OwnerAbility 始终指向创建它的那次施法。
    public sealed class ProjectileContext : GraphContext
    {
        public AbilityInstance OwnerAbility { get; }
        internal override AbilityContext Cast => OwnerAbility.Context;
        public uint ProjectileId { get; }
        internal FixedVector2 EndPosition;
        public bool IsReturning { get; internal set; }
        public FixedVector2 Direction { get; }
        internal FixedVector2 TravelDirection { get; set; }
        public BattleEntityId HitTarget { get; private set; }
        public FixedVector2 HitPosition { get; private set; }
        public int HitIndex { get; private set; }
        internal override FixedPoint SearchRange { get; }

        internal ProjectileContext(uint id, AbilityContext source, CreateProjectileNode launch, GraphValue[] inputs, FixedVector2 direction)
            : base(source.Battle, source.Caster, source.Origin, launch.Data.Variables, launch.Data.Inputs, inputs)
        {
            OwnerAbility = source.Instance;
            ProjectileId = id;
            bool tracking = launch.Data.Projectile.Type == ProjectileType.Tracking;
            Direction = direction;
            TravelDirection = Direction;
            SearchRange = tracking ? source.SearchRange : launch.Data.Projectile.Range;
        }

        internal void Hit(GraphNode node, BattleEntityId target, FixedVector2 position, int index)
        {
            HitTarget = target;
            HitPosition = position;
            HitIndex = index;
            try { node.Execute(this); }
            finally
            {
                HitTarget = default;
                HitPosition = default;
                HitIndex = 0;
            }
        }
    }

    public enum BuffRemoveReason { Expired, Dispelled, Death, Replaced, Consumed, Cancelled, SourceLost }

    public sealed class BuffContext : GraphContext
    {
        public AbilityInstance? OwnerAbility { get; }
        internal AbilitySlot SourceSlot { get; }
        internal override AbilityContext Cast => OwnerAbility?.Context;
        public BattleEntityId Owner { get; }
        public int StackCount { get; internal set; }
        internal BuffInstance Instance { get; set; }
        internal bool RemoveRequested { get; set; }

        internal override FixedPoint SearchRange { get; }

        internal BuffContext(BuffGraphDefinition definition,
            BattleUnit caster, BattleEntityId owner, BattleEffectContext origin, GraphValue[] inputs,
            FixedPoint searchRange, AbilityInstance? ownerAbility = null, AbilitySlot slot = default)
            : base(ownerAbility.HasValue ? ownerAbility.Value.Context.Battle : caster.Battle, caster, origin,
                definition.Variables, definition.Inputs, inputs, definition.ParameterCount)
        {
            OwnerAbility = ownerAbility;
            SourceSlot = ownerAbility?.Spec.Slot ?? slot;
            Owner = owner;
            SearchRange = searchRange;
        }
    }
}
