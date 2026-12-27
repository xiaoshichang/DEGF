using System.Collections.Generic;
using FixedNumerics;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>在途表现状态。追踪弹提供目标，直线弹提供下一步位移。命中记录和施法变量仅留在权威端。</summary>
    public struct BattleProjectileState
    {
        [BattleProperty] public uint Id;
        [BattleProperty] public uint ActionSequence;
        [BattleProperty] public uint TargetId;
        [BattleProperty] public FixedVector2 Position;
        [BattleProperty] public FixedPoint LaunchTime;
        [BattleProperty] public int Damage;
        // 出手时强化已被消费，飞行中的箭独立保留表现标记。
        [BattleProperty] public bool Empowered;
        [BattleProperty] public AbilitySlot Slot;
        [BattleProperty] public FixedVector2 Step;
    }

    /// <summary>共用身份、时间与速度积分。各类弹道自行判定目标、推进轨迹及终止条件。</summary>
    public abstract class BattleProjectile
    {
        public uint Id { get; }
        public BattleEffectContext Origin { get; }
        public FixedVector2 Position { get; protected set; }
        public FixedPoint Speed { get; }
        internal FixedPoint Remainder { get; private set; }
        internal virtual BattleEntityId Target => default;
        internal virtual FixedPoint Damage => 0;
        internal virtual AbilitySlot Slot => AbilitySlot.BasicAttack;
        internal virtual FixedVector2 Step => default;
        protected FixedPoint StepDistance => (Speed + Remainder) / BattleInstance.FrameRate;

        internal BattleProjectile(uint id, FixedVector2 origin, FixedPoint speed, BattleEffectContext source)
        {
            Id = id;
            Position = origin;
            Speed = speed;
            Origin = source;
        }

        internal bool Advance(BattleInstance battle, BattleEntitySystem entities)
        {
            if (Origin.CommitTime >= battle.Time) return true;
            var start = Position;
            var distance = StepDistance;
            bool active = Move(battle, entities, distance);
            if (!active) OnDestroy();
            Remainder += Speed - (start == Position ? 0 : distance * BattleInstance.FrameRate);
            return active;
        }

        internal virtual void OnDestroy() { }
        internal abstract bool Move(BattleInstance battle, BattleEntitySystem entities, FixedPoint distance);
    }

    internal sealed class TrackingProjectile : BattleProjectile
    {
        private readonly BattleDamageRequest _hit;
        internal override BattleEntityId Target => _hit.Target;
        internal override FixedPoint Damage => _hit.Amount;
        internal bool Empowered { get; }

        internal TrackingProjectile(uint id, FixedVector2 origin, FixedPoint speed, in BattleDamageRequest hit, bool empowered)
            : base(id, origin, speed, hit.Context)
        {
            _hit = hit;
            Empowered = empowered;
        }

        internal override bool Move(BattleInstance battle, BattleEntitySystem entities, FixedPoint distance)
        {
            if (!entities.TryGetEntity(Target, out var entity) || entity is not BattleHero target ||
                !BattleTargetRules.IsSelectable(target)) return false;
            Position = FixedVector2.MoveTowards(Position, target.Transform.Position, distance);
            if (Position != target.Transform.Position) return true;
            battle.GetSystem<BattleSettlementSystem>().Enqueue(_hit);
            return false;
        }
    }

    /// <summary>按发射顺序统一编号、推进、回收和发布。发射步停在出手点。</summary>
    public sealed class BattleProjectileSystem : BattleSystem
    {
        internal const int MaxPerHero = 64;
        private readonly List<BattleProjectile> _active = new();
        private BattleEntitySystem _entities;

        public IReadOnlyList<BattleProjectile> Active => _active;
        internal uint LastId { get; private set; }

        protected override void OnInit() => _entities = Battle.GetSystem<BattleEntitySystem>();

        private bool HasSpace(BattleEntityId owner)
        {
            if (_active.Count < MaxPerHero) return true;
            int count = 0;
            foreach (var shot in _active)
                if (shot.Origin.Instigator == owner && ++count == MaxPerHero) return false;
            return true;
        }

        internal void Launch(FixedVector2 origin, FixedPoint speed, in BattleDamageRequest hit, bool empowered)
        {
            if (HasSpace(hit.Context.Instigator))
                _active.Add(new TrackingProjectile(checked(++LastId), origin, speed, hit, empowered));
        }

        internal bool CreateProjectile(AbilityContext source, CreateProjectileNode node, GraphValue[] inputs)
        {
            if (!HasSpace(source.Caster.Id)) return false;
            var graph = new ProjectileGraph(checked(++LastId), source, node, inputs);
            _active.Add(node.Data.ProjectileType switch
            {
                ProjectileType.Linear => new LinearProjectile(graph),
                _ => throw new System.ArgumentOutOfRangeException(nameof(node))
            });
            graph.Launch();
            return true;
        }

        // 仅锁定该目标的弹道随其死亡清理。
        internal void InvalidateTarget(BattleEntityId id) => _active.RemoveAll(p => p.Target == id);

        public override void FixedTick(in FixedFrameContext context)
        {
            int keep = 0;
            for (int i = 0; i < _active.Count; ++i)
            {
                var shot = _active[i];
                if (shot.Advance(Battle, _entities)) _active[keep++] = shot;
            }
            _active.RemoveRange(keep, _active.Count - keep);
        }

        internal void Publish()
        {
            var entities = _entities.Entities;
            for (int i = 0; i < entities.Count; ++i)
                if (entities[i] is BattleHero hero) hero.Abilities.Projectiles.Clear();

            foreach (var shot in _active)
            {
                var source = (BattleHero)_entities.GetEntity(shot.Origin.Instigator);
                source.Abilities.Projectiles.Add(new BattleProjectileState
                {
                    Id = shot.Id, ActionSequence = shot.Origin.ActionSequence, TargetId = shot.Target.Value,
                    Empowered = shot is TrackingProjectile { Empowered: true },
                    Position = shot.Position, LaunchTime = shot.Origin.CommitTime, Damage = shot.Damage.ToInt(),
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
