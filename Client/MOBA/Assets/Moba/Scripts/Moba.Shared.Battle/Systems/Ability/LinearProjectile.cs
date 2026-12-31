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
        // 每枚弹道单独计算穿透序号。共享名单只参与同批排重。
        internal readonly List<BattleEntityId> SharedHits;
        internal readonly BattleEntityId Exclude;
        private readonly FixedPoint _radius;
        internal int Limit => Definition.Limit;
        internal FixedPoint Remaining { get; private set; }
        internal override IReadOnlyList<BattleEntityId> Hits => _hits;
        internal override FixedVector2 Step => Remaining == 0
            ? FixedVector2.MoveTowards(Position, Context.Caster.Transform.Position, StepDistance) - Position
            : Context.Direction * FixedMath.Min(StepDistance, Remaining);

        internal LinearProjectile(ProjectileGraph graph, FixedVector2 origin, List<BattleEntityId> shared, BattleEntityId exclude)
            : base(graph, origin)
        {
            SharedHits = shared;
            Exclude = exclude;
            Remaining = Definition.Range;
            _radius = Definition.Width / 2;
        }

        internal override bool Move(BattleInstance battle, BattleEntitySystem entities, FixedPoint distance)
        {
            _contacts.Clear();
            var circle = new Circle2D(Position, _radius);
            Context.IsReturning = Remaining == 0;
            var remaining = Remaining;
            if (Context.IsReturning)
            {
                var home = Context.Caster.Transform.Position;
                remaining = FixedVector2.Distance(Position, home);
                if (!FixedVector2.TryNormalize(home - Position, out var direction))
                {
                    return false;
                }
                Context.TravelDirection = direction;
            }
            var motion = Context.TravelDirection * distance;
            foreach (var entity in entities.Entities)
            {
                if (entity is not BattleUnit unit || !unit.Life.IsAlive || !BattleTargetRules.IsEnemy(Context.Caster, unit)
                    || unit.Id == Exclude || (SharedHits ?? _hits).Contains(unit.Id))
                {
                    continue;
                }

                var start = unit.Movement.StepStart;
                var target = new Circle2D(start, unit.Collision.Radius);
                var sweep = new Geometry2D.Sweep(circle, motion);
                var delta = new Geometry2D.WideVector(unit.Transform.Position - start);
                if (!sweep.AgainstCircle(target, delta, Geometry2D.Intersects(circle, target), out _))
                {
                    continue;
                }
                // 最后一步可能只飞行一部分时间。保持双方完整速度，只接收飞行结束前的接触。
                if (distance > remaining && sweep.Time.SignAt(remaining, -distance) < 0)
                {
                    continue;
                }
                _contacts.Add((sweep.Time, unit.Id));
            }
            _contacts.Sort((a, b) =>
            {
                int order = a.Time.CompareTo(b.Time);
                return order != 0 ? order : a.Target.Value.CompareTo(b.Target.Value);
            });
            foreach (var contact in _contacts)
            {
                _hits.Add(contact.Target);
                SharedHits?.Add(contact.Target);
                var position = contact.Time.Evaluate(new Geometry2D.WideVector(Position), new Geometry2D.WideVector(motion), 1);
                battle.Events.Add(new BattleEvent(BattleEventType.SkillHit, contact.Target, 0,
                    Origin.Instigator, Origin.ActionSequence, Slot, position, Definition.Id, Id, Origin.AbilityId, _hits.Count == Limit));
                Graph.Hit(contact.Target, position, _hits.Count - 1);
                if (_hits.Count == Limit)
                {
                    Position = position;
                    return false;
                }
            }
            if (distance >= remaining)
            {
                Position = Context.IsReturning ? Context.Caster.Transform.Position : Position + Context.Direction * Remaining;
                if (Definition.Type != ProjectileType.Returning || Context.IsReturning)
                {
                    return false;
                }
                _hits.Clear();
                Remaining = 0;
                return BattleMovementCodec.InMap(Position);
            }
            Position += motion;
            if (!Context.IsReturning && motion != FixedVector2.Zero)
            {
                Remaining -= distance;
            }
            return BattleMovementCodec.InMap(Position);
        }
    }
}
