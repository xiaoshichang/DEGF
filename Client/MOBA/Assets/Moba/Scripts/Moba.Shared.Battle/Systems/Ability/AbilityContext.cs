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

    // 对外提供只读视图。写入只经由编译好的节点输出完成。
    public readonly struct GraphVariables
    {
        private readonly AbilityVariableDefinition[] _definitions;
        private readonly GraphValue[] _values;
        public int Count => _definitions.Length;
        public AbilityVariableDefinition Definition(int index) => _definitions[index];
        public GraphValue this[int index] => _values[index];

        internal int Index(string name)
        {
            for (int i = 0; i < _definitions.Length; ++i)
            {
                if (_definitions[i].Name == name)
                {
                    return i;
                }
            }
            throw new InvalidOperationException($"未找到已绑定的变量 {name}。");
        }

        internal GraphVariables(AbilityVariableDefinition[] definitions, GraphValue[] values)
        {
            _definitions = definitions;
            _values = values;
        }
    }

    public abstract class GraphContext
    {
        private readonly GraphValue[] _locals;
        public BattleUnit Caster { get; }
        public BattleInstance Battle { get; }
        public BattleEffectContext Origin { get; internal set; }
        public GraphVariables Input { get; }
        public GraphVariables Variables { get; }

        internal GraphContext(BattleInstance battle, BattleUnit caster, BattleEffectContext origin, AbilityVariableDefinition[] variables,
            AbilityVariableDefinition[] inputs, GraphValue[] values)
        {
            Caster = caster;
            Battle = battle;
            Origin = origin;
            Input = new GraphVariables(inputs, values);
            _locals = variables.Length == 0 ? Array.Empty<GraphValue>() : new GraphValue[variables.Length];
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
        public bool IsReturning { get; internal set; }
        public FixedVector2 Direction { get; }
        internal FixedVector2 TravelDirection { get; set; }
        public BattleEntityId HitTarget { get; private set; }
        public FixedVector2 HitPosition { get; private set; }
        public int HitIndex { get; private set; }
        internal override FixedPoint SearchRange { get; }

        internal ProjectileContext(uint id, AbilityContext source, CreateProjectileNode launch, GraphValue[] inputs)
            : base(source.Battle, source.Caster, source.Origin, launch.Data.Variables, launch.Data.Inputs, inputs)
        {
            OwnerAbility = source.Instance;
            ProjectileId = id;
            bool tracking = launch.Data.Projectile.Type == ProjectileType.Tracking;
            Direction = tracking ? source.Caster.Transform.Direction : source.Target.Vector;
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

    // 每种时机只携带本次事件的数据。共用输入、层数和局部变量留在 BuffContext。
    internal interface IBuffEvent { }

    internal readonly struct BuffTick : IBuffEvent
    {
        internal readonly int Index;
        internal BuffTick(int index) => Index = index;
    }

    internal readonly struct BuffRemoved : IBuffEvent
    {
        internal readonly BuffRemoveReason Reason;
        internal BuffRemoved(BuffRemoveReason reason) => Reason = reason;
    }

    internal readonly struct BuffStackChange : IBuffEvent
    {
        internal readonly int Previous;
        internal BuffStackChange(int previous) => Previous = previous;
    }

    internal readonly struct BuffAttackRelease : IBuffEvent
    {
        internal readonly BattleEntityId Target;
        internal readonly FixedPoint Damage;
        internal readonly bool IsOverride;

        internal BuffAttackRelease(AbilityContext attack, bool isOverride)
        {
            Target = attack.Target.EntityId;
            Damage = attack.AttackDamage;
            IsOverride = isOverride;
        }
    }

    internal readonly struct BuffAbilityCommit : IBuffEvent
    {
        internal readonly int AbilityId;
        internal readonly bool IsOverride;
        internal BuffAbilityCommit(int id, bool isOverride) => (AbilityId, IsOverride) = (id, isOverride);
    }

    internal readonly struct BuffDamageTaken : IBuffEvent
    {
        internal readonly BattleDamageResult Result;
        internal BuffDamageTaken(BattleDamageResult result) => Result = result;
    }

    internal readonly struct BuffAttackHit : IBuffEvent
    {
        internal readonly BattleDamageResult Result;
        internal BuffAttackHit(BattleDamageResult result) => Result = result;
    }

    internal readonly struct BuffShieldAbsorb : IBuffEvent
    {
        internal readonly BattleDamageRequest Incoming;
        internal readonly int AbsorbedDamage;
        internal BuffShieldAbsorb(BattleDamageRequest incoming, int amount)
        {
            Incoming = incoming;
            AbsorbedDamage = amount;
        }
    }

    public sealed class BuffContext : GraphContext
    {
        public AbilityInstance? OwnerAbility { get; }
        internal override AbilityContext Cast => OwnerAbility?.Context;
        public BattleEntityId Owner { get; }
        public int StackCount { get; internal set; }
        internal BuffInstance Instance { get; set; }
        internal bool RemoveRequested { get; set; }

        // 单次回调的数据由 BuffGraph 压入，退出时恢复。图的变量、输入和层数独立保留。
        internal IBuffEvent EventData { get; private set; }
        internal T Event<T>() where T : struct, IBuffEvent => (T)EventData;
        public int TickIndex => EventData is BuffTick tick ? tick.Index : 0;
        public BuffRemoveReason RemoveReason => EventData is BuffRemoved removed ? removed.Reason : default;

        internal readonly struct EventScope : System.IDisposable
        {
            private readonly BuffContext _owner;
            private readonly IBuffEvent _previous;

            internal EventScope(BuffContext owner, IBuffEvent data)
            {
                _owner = owner;
                _previous = owner.EventData;
                owner.EventData = data;
            }

            public void Dispose() => _owner.EventData = _previous;
        }

        internal override FixedPoint SearchRange { get; }

        internal BuffContext(AbilityVariableDefinition[] variables, AbilityVariableDefinition[] declarations,
            BattleUnit caster, BattleEntityId owner, BattleEffectContext origin, GraphValue[] inputs,
            FixedPoint searchRange, AbilityInstance? ownerAbility = null)
            : base(ownerAbility.HasValue ? ownerAbility.Value.Context.Battle : caster.Battle, caster, origin, variables, declarations, inputs)
        {
            OwnerAbility = ownerAbility;
            Owner = owner;
            SearchRange = searchRange;
        }
    }
}
