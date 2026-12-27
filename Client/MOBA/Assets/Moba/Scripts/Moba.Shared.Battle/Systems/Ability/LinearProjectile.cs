using System.Collections.Generic;
using Collision2D;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>直线弹只负责相对扫掠和穿透去重。每次接触交还各自的发射节点结算，可以越过 Lane 低墙。</summary>
    internal sealed class LinearProjectile : BattleProjectile
    {
        private readonly List<(Geometry2D.ContactTime Time, BattleEntityId Target)> _contacts = new();
        private readonly List<BattleEntityId> _hits = new();
        private readonly FixedPoint _radius;
        internal ProjectileGraph Graph { get; }
        internal ProjectileContext Context => Graph.Context;
        internal int NodeId => Graph.Node.Data.Id;
        internal int Limit => Graph.Node.Data.Limit;
        internal FixedPoint Remaining { get; private set; }
        internal IReadOnlyList<BattleEntityId> Hits => _hits;
        internal override AbilitySlot Slot => Context.OwnerAbility.Spec.Slot;
        internal override FixedVector2 Step => Context.Direction * FixedMath.Min(StepDistance, Remaining);

        internal LinearProjectile(ProjectileGraph graph)
            : base(graph.Context.ProjectileId, graph.Context.Caster.Transform.Position, graph.Node.Data.Speed, graph.Context.Origin)
        {
            Graph = graph;
            Remaining = graph.Node.Data.Range;
            _radius = graph.Node.Data.Width / 2;
        }

        internal override void OnDestroy() => Graph.Destroy();

        internal override bool Move(BattleInstance battle, BattleEntitySystem entities, FixedPoint distance)
        {
            _contacts.Clear();
            var circle = new Circle2D(Position, _radius);
            var motion = Context.Direction * distance;
            foreach (var entity in entities.Entities)
            {
                if (entity is not BattleHero hero || !hero.Life.IsAlive || !BattleTargetRules.IsEnemy(Context.Caster, hero)
                    || _hits.Contains(hero.Id)) continue;

                var start = hero.Movement.StepStart;
                var target = new Circle2D(start, hero.Collision.Radius);
                var sweep = new Geometry2D.Sweep(circle, motion);
                var delta = new Geometry2D.WideVector(hero.Transform.Position - start);
                if (!sweep.AgainstCircle(target, delta, Geometry2D.Intersects(circle, target), out _)) continue;
                // 最后一步可能只飞行一部分时间。保持双方完整速度，只接收飞行结束前的接触。
                if (distance > Remaining && sweep.Time.SignAt(Remaining, -distance) < 0) continue;
                _contacts.Add((sweep.Time, hero.Id));
            }
            _contacts.Sort((a, b) =>
            {
                int order = a.Time.CompareTo(b.Time);
                return order != 0 ? order : a.Target.Value.CompareTo(b.Target.Value);
            });
            foreach (var contact in _contacts)
            {
                _hits.Add(contact.Target);
                battle.Events.Add(new BattleEvent(BattleEventType.SkillHit, contact.Target, 0, Origin.Instigator, Origin.ActionSequence));
                var position = contact.Time.Evaluate(new Geometry2D.WideVector(Position), new Geometry2D.WideVector(motion), 1);
                Graph.Hit(contact.Target, position, _hits.Count - 1);
                if (_hits.Count == Limit) return false;
            }
            if (distance >= Remaining) return false;
            Position += motion;
            if (motion != FixedVector2.Zero) Remaining -= distance;
            return BattleMovementCodec.InMap(Position);
        }
    }
}
