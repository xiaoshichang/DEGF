using System.Collections.Generic;
using FixedNumerics;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>在途表现状态。追踪弹提供目标，直线弹提供下一步位移。命中记录和施法变量仅留在权威端。</summary>
    public struct BattleProjectileState
    {
        public uint Id;
        [BattleProperty] public uint SourceId;
        [BattleProperty] public uint ActionSequence;
        [BattleProperty] public uint TargetId;
        [BattleProperty] public FixedVector2 Position;
        [BattleProperty] public FixedPoint LaunchTime;
        [BattleProperty] public int Damage;
        // 发射后即使覆盖 Buff 消失，仍由实际发射技能决定弹道、命中和表现。
        [BattleProperty] public int AbilityId;
        [BattleProperty] public int ProjectileDefId;
        [BattleProperty] internal byte SlotIndex;
        public AbilitySlot Slot { get => (AbilitySlot)SlotIndex; set => SlotIndex = (byte)value; }
        [BattleProperty] public FixedVector2 Step;
    }

    /// <summary>共用身份、时间与速度积分。各类弹道自行判定目标、推进轨迹及终止条件。</summary>
    public abstract class BattleProjectile
    {
        internal ProjectileGraph Graph { get; }
        internal ProjectileContext Context => Graph.Context;
        internal ProjectileDefinition Definition => Graph.Node.Data.Projectile;
        public uint Id { get; }
        public BattleEffectContext Origin { get; }
        internal FixedPoint LaunchTime { get; }
        public FixedVector2 Position { get; protected set; }
        public FixedPoint Speed { get; }
        internal FixedPoint Remainder { get; private set; }
        internal virtual IReadOnlyList<BattleEntityId> Hits => null;
        internal virtual BattleEntityId Target => default;
        internal virtual FixedPoint Damage => 0;
        internal AbilitySlot Slot => Context.OwnerAbility.Spec.Slot;
        internal virtual FixedVector2 Step => default;
        protected FixedPoint StepDistance => (Speed + Remainder) / BattleInstance.FrameRate;

        internal BattleProjectile(ProjectileGraph graph, FixedVector2 origin)
        {
            Graph = graph;
            Id = Context.ProjectileId;
            Position = origin;
            Speed = Definition.Speed;
            Origin = Context.Origin;
            LaunchTime = Context.Battle.Time;
        }

        internal bool Advance(BattleInstance battle, BattleEntitySystem entities)
        {
            if (LaunchTime >= battle.Time)
            {
                return true;
            }
            var start = Position;
            var distance = StepDistance;
            bool active = Move(battle, entities, distance);
            if (!active)
            {
                OnDestroy();
                return false;
            }
            // 弹射接触重叠目标也消耗本步，直线弹微小位移取整为零时仍需累积余量。
            Remainder += Speed - (start == Position && !Target.IsValid ? 0 : distance * BattleInstance.FrameRate);
            return true;
        }

        internal void OnDestroy()
        {
            Context.EndPosition = Position;
            Graph.Destroy();
        }
        internal abstract bool Move(BattleInstance battle, BattleEntitySystem entities, FixedPoint distance);
    }

    internal sealed class TrackingProjectile : BattleProjectile
    {
        private BattleEntityId _target;
        private readonly List<BattleEntityId> _hits;
        internal override IReadOnlyList<BattleEntityId> Hits => _hits;
        internal override BattleEntityId Target => _target;
        internal override FixedPoint Damage => Context.Cast.AttackDamage;

        internal TrackingProjectile(ProjectileGraph graph, FixedVector2 origin) : base(graph, origin)
        {
            _target = Context.OwnerAbility.Target.EntityId;
            if (Definition.BounceRadius > 0)
            {
                _hits = new List<BattleEntityId>(Definition.Limit);
            }
        }

        internal override bool Move(BattleInstance battle, BattleEntitySystem entities, FixedPoint distance)
        {
            if (!entities.TryGetEntity(Target, out var entity) || entity is not BattleUnit target ||
                !BattleTargetRules.IsSelectable(target))
            {
                return false;
            }
            if (FixedVector2.TryNormalize(target.Transform.Position - Position, out var direction))
            {
                Context.TravelDirection = direction;
            }
            Position = FixedVector2.MoveTowards(Position, target.Transform.Position, distance);
            if (Position != target.Transform.Position)
            {
                return true;
            }
            int index = _hits?.Count ?? 0;
            _hits?.Add(Target);
            var next = default(BattleEntityId);
            if (_hits != null && _hits.Count < Definition.Limit)
            {
                var query = new BattleTargetQuery(Origin.Instigator, Position, Definition.BounceRadius, BattleTargetRelation.Enemy);
                battle.GetSystem<BattleTargetingSystem>().TryFindTarget(query, out next, _hits);
            }
            battle.Events.Add(new BattleEvent(BattleEventType.SkillHit, Target, 0, Origin.Instigator,
                Origin.ActionSequence, Slot, Position, Definition.Id, Id, Origin.AbilityId, !next.IsValid));
            Graph.Hit(Target, Position, index);
            _target = next;
            return next.IsValid;
        }
    }

    /// <summary>按发射顺序统一编号、推进、回收和发布。发射步停在出手点。</summary>
    public sealed class BattleProjectileSystem : BattleSystem
    {
        internal const int MaxPerUnit = 64;
        internal const int Capacity = MaxPerUnit * BattleSeat.Capacity;
        private readonly List<BattleProjectile> _active = new();
        private BattleEntitySystem _entities;

        public IReadOnlyList<BattleProjectile> Active => _active;
        internal uint LastId { get; private set; }

        protected override void OnInit() => _entities = Battle.GetSystem<BattleEntitySystem>();

        internal bool CreateProjectile(AbilityContext source, CreateProjectileNode node, GraphValue[] inputs,
            FixedVector2 origin, FixedVector2 direction, BattleEntityId exclude)
        {
            int count = node.Data.Count;
            if (_active.Count + count > Capacity) return false;
            if (_active.Count + count > MaxPerUnit)
            {
                int total = count;
                foreach (var shot in _active)
                {
                    if (shot.Origin.Instigator == source.Caster.Id && ++total > MaxPerUnit) return false;
                }
            }

            var shared = node.Data.ShareHits ? new List<BattleEntityId>() : null;
            for (int i = 0; i < count; ++i)
            {
                var graph = new ProjectileGraph(checked(++LastId), source, node, inputs, node.Rotate(direction, i));
                _active.Add(node.Data.Projectile.Type switch
                {
                    ProjectileType.Linear or ProjectileType.Returning => new LinearProjectile(graph, origin, shared, exclude),
                    ProjectileType.Tracking => new TrackingProjectile(graph, origin),
                    _ => throw new System.ArgumentOutOfRangeException(nameof(node))
                });
                graph.Launch();
            }
            return true;
        }

        // 仅锁定该目标的弹道随其死亡清理。
        internal void InvalidateTarget(BattleEntityId id)
        {
            int keep = 0;
            for (int i = 0; i < _active.Count; ++i)
            {
                var shot = _active[i];
                if (shot.Target == id || shot.Origin.Instigator == id && shot.Definition.Type == ProjectileType.Returning)
                {
                    shot.OnDestroy();
                }
                else
                {
                    _active[keep++] = shot;
                }
            }
            _active.RemoveRange(keep, _active.Count - keep);
        }

        public override void FixedTick(in FixedFrameContext context)
        {
            int keep = 0;
            for (int i = 0; i < _active.Count; ++i)
            {
                var shot = _active[i];
                if (shot.Advance(Battle, _entities))
                {
                    _active[keep++] = shot;
                }
            }
            _active.RemoveRange(keep, _active.Count - keep);
        }

        internal void Publish(Dictionary<uint, BattleProjectileState> shots)
        {
            shots.Clear();
            foreach (var shot in _active)
            {
                shots.Add(shot.Id, new BattleProjectileState
                {
                    SourceId = shot.Origin.Instigator.Value,
                    Id = shot.Id, ActionSequence = shot.Origin.ActionSequence, TargetId = shot.Target.Value,
                    AbilityId = shot.Origin.AbilityId,
                    ProjectileDefId = shot.Definition.Id,
                    Position = shot.Position, LaunchTime = shot.LaunchTime, Damage = shot.Damage.ToInt(),
                    Slot = shot.Slot, Step = shot.Step
                });
            }
        }

        protected override void OnUnInit()
        {
            _active.Clear();
            _entities = null;
        }
    }
}
