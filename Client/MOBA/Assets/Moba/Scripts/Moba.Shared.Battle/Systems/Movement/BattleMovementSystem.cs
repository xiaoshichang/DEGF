using System.Collections.Generic;
using Collision2D;
using FixedTick;
using FixedNumerics;

namespace Moba.Battle
{
    // 独立击退随受击者的 Buff 计时。按起点和已过时间求位移，不累计逐帧舍入误差。
    internal sealed class KnockbackMotion
    {
        internal readonly KnockbackNode Node;
        internal readonly FixedVector2 Start, Direction;
        internal readonly List<BattleEntityId> Hits = new();
        internal bool Wall;

        internal KnockbackMotion(BuffInstance buff, KnockbackNode node)
        {
            Node = node;
            Start = buff.Owner.Transform.Position;
            var caster = buff.Context.Caster.Transform;
            Direction = FixedVector2.TryNormalize(Start - caster.Position, out var dir) ? dir : caster.Direction;
        }
    }

    /// <summary>权威与预测实体共用方向和路径移动。代理只接收已验证的权威状态。</summary>
    public sealed class BattleMovementSystem : BattleSystem
    {
        private readonly List<BuffInstance> _kicks = new();
        private readonly List<(Geometry2D.ContactTime Time, BattleUnit Target)> _contacts = new();
        private BattleNavigationSystem _navigation;
        private BattleEntitySystem _entities;
        private readonly List<(AbilityContext Cast, FixedVector2 End, bool Last)> _charges = new();

        protected override void OnInit()
        {
            _navigation = Battle.GetSystem<BattleNavigationSystem>();
            _entities = Battle.GetSystem<BattleEntitySystem>();
        }

        // 同一权威落点与阶段时钟驱动两端。移动前位置由 Movement.Advance 保留，供弹道相对扫掠。
        private void AdvanceDash(BattleUnit unit, BattleActionState action)
        {
            var now = Battle.Time;
            if (now <= action.PhaseStartTime)
            {
                return;
            }
            var start = unit.Transform.Position;
            var query = _navigation.Query(unit.Definition.PathingRadius);
            var from = new NavPoint(start);
            var end = new NavPoint(action.Point);
            var remaining = action.PhaseStartTime + action.PhaseDuration - now;
            var destination = action.Point;
            if (remaining > 0)
            {
                var previous = FixedPoint.FromRatio((long)Battle.CurrentFrameID, BattleInstance.FrameRate);
                var amount = (now - previous) / (remaining + now - previous);
                var next = query.Snap(from, new NavPoint(FixedVector2.Lerp(start, action.Point, amount)));
                if (!query.CanMove(next, end))
                {
                    return;
                }
                destination = next.Position;
            }
            else if (!query.CanMove(from, end))
            {
                unit.Action.End();
                return;
            }
            if (unit.SimulationMode == BattleEntitySimulationMode.Prediction)
            {
                unit.Transform.SetPosition(destination);
                // 组合技能落地后可能继续等待、分支或再次位移，预测端只还原位置，阶段由权威端给出。
                if (remaining <= 0 && unit.Definition.Resolve(action.Slot, action.AbilityId).Graph.PredictDashRecovery)
                {
                    unit.Action.PredictLanding(now);
                }
                return;
            }
            var cast = unit.Action.Instance.Value.Context;
            if (cast.Spec.Ability.Graph.HasDashHit)
            {
                if (cast.DashTarget.IsValid)
                {
                    if (cast.Push == null || PushStopped(cast, destination - start, remaining <= 0))
                    {
                        Land(cast);
                        return;
                    }
                }
                else
                {
                    _charges.Add((cast, destination, remaining <= 0));
                    return;
                }
            }
            unit.Transform.SetPosition(destination);
            if (remaining <= 0)
            {
                Land(cast);
            }
        }

        // 两个移动圆取最早接触。到接触点暂停本步，等首击和控制依次结算后再决定是否继续。
        private void AdvanceCharge(AbilityContext cast, FixedVector2 end, bool last)
        {
            var unit = cast.Caster;
            var start = unit.Transform.Position;
            var motion = end - start;
            var circle = new Circle2D(start, cast.Spec.Ability.Shape.Width / 2);
            Geometry2D.ContactTime first = default;
            BattleHero victim = null;
            Geometry2D.WideVector victimMotion = default;
            foreach (var entity in _entities.Entities)
            {
                if (entity is not BattleHero enemy || !enemy.Life.IsAlive || !BattleTargetRules.IsEnemy(unit, enemy))
                {
                    continue;
                }
                var target = new Circle2D(enemy.Movement.StepStart, enemy.Collision.Radius);
                var sweep = new Geometry2D.Sweep(circle, motion);
                var destination = enemy.Transform.Position;
                foreach (var charge in _charges)
                {
                    if (charge.Cast.Caster == enemy)
                    {
                        destination = charge.End;
                        break;
                    }
                }
                var delta = new Geometry2D.WideVector(destination - target.Center);
                if (!sweep.AgainstCircle(target, delta, Geometry2D.Intersects(circle, target), out _))
                {
                    continue;
                }
                int order = victim == null ? -1 : sweep.Time.CompareTo(first);
                if (order < 0 || order == 0 && enemy.Id.Value < victim.Id.Value)
                {
                    first = sweep.Time;
                    victim = enemy;
                    victimMotion = delta;
                }
            }
            if (victim == null)
            {
                unit.Transform.SetPosition(end);
                if (last)
                {
                    Land(cast);
                }
                return;
            }
            var query = _navigation.Query(unit.Definition.PathingRadius);
            var point = first.Evaluate(new Geometry2D.WideVector(start), new Geometry2D.WideVector(motion), 1);
            unit.Transform.SetPosition(query.Snap(new NavPoint(start), new NavPoint(point)).Position);
            cast.DashTarget = victim.Id;
            var targetPoint = first.Evaluate(new Geometry2D.WideVector(victim.Movement.StepStart), victimMotion, 1);
            Battle.Events.Add(new BattleEvent(BattleEventType.SkillHit, victim.Id, 0, unit.Id, cast.Instance.ActionSequence,
                cast.Spec.Slot, targetPoint, abilityId: cast.Spec.AbilityId));
            cast.Spec.Ability.Graph.Dash.OnHit.Execute(cast);
        }

        internal void ResolveContact(AbilityContext cast)
        {
            var unit = cast.Caster;
            if (unit.Action.Instance?.Context != cast || !unit.Life.IsAlive)
            {
                return;
            }
            if (cast.Push == null || !cast.Push.Owner.Life.IsAlive)
            {
                Land(cast);
                return;
            }
            if (unit.Transform.Position == cast.DashEnd)
            {
                var victim = cast.Push.Owner;
                var query = _navigation.Query(victim.Definition.PathingRadius);
                if (AtWall(query, new NavPoint(victim.Transform.Position), cast.Target.Vector))
                {
                    cast.Push.Graph.OnWallHit();
                }
                Land(cast);
                return;
            }
            // 从接触点按原速度走完余程，避免在下一步补走接触帧的余量。
            var action = unit.Action.Current;
            var distance = FixedVector2.Distance(unit.Transform.Position, cast.DashEnd);
            var duration = Battle.Time - action.PhaseStartTime + FixedMath.Max(distance / cast.Spec.Ability.Graph.Dash.Data.Speed,
                FixedPoint.FromRatio(1, BattleInstance.FrameRate));
            unit.Action.ChangePhase(AbilityPhase.Dashing, action.PhaseStartTime, duration, cast.DashEnd);
        }

        // 落点恰在净空边上时 TraceSegment 仍可达。沿冲锋方向多查两个定点刻度，包含同时触墙的情况。
        private static bool AtWall(NavMeshQuery query, NavPoint end, FixedVector2 direction) =>
            !query.CanMove(end, new NavPoint(end.Position + direction * FixedPoint.FromRaw(2)));

        private bool PushStopped(AbilityContext cast, FixedVector2 delta, bool last)
        {
            var push = cast.Push;
            var target = push.Owner;
            var start = target.Transform.Position;
            var query = _navigation.Query(target.Definition.PathingRadius);
            var to = new NavPoint(start + delta);
            var from = new NavPoint(start);
            if (query.TraceSegment(from, to, out var hit))
            {
                target.Transform.SetPosition(to.Position);
                if (last && AtWall(query, to, cast.Target.Vector))
                {
                    push.Graph.OnWallHit();
                }
                return false;
            }
            // 冲锋者的终点已按自身净空裁剪。被推者更早撞墙时，两者只前进同一段距离。
            target.Transform.SetPosition(hit.Position.Position);
            var caster = cast.Caster;
            var origin = new NavPoint(caster.Transform.Position);
            var contact = new NavPoint(origin.Position + (hit.Position.Position - start));
            caster.Transform.SetPosition(_navigation.Query(caster.Definition.PathingRadius).Snap(origin, contact).Position);
            push.Graph.OnWallHit();
            return true;
        }

        private void AdvanceKnockback(BuffInstance buff)
        {
            var target = buff.Owner;
            var motion = buff.Motion;
            var shape = buff.Context.Cast.Spec.Ability.Shape;
            var distance = Battle.Time >= buff.End ? shape.Distance :
                shape.Distance * (Battle.Time - buff.Start) / (buff.End - buff.Start);
            var query = _navigation.Query(target.Definition.PathingRadius);
            var end = new NavPoint(motion.Start + motion.Direction * distance);
            if (!query.TraceSegment(new NavPoint(target.Transform.Position), end, out var hit))
            {
                motion.Wall = true;
                end = hit.Position;
            }
            else if (Battle.Time >= buff.End)
            {
                motion.Wall = AtWall(query, end, motion.Direction);
            }
            target.Transform.SetPosition(end.Position);
            _kicks.Add(buff);
        }

        // 全员落点确定后做相对扫掠。每条轨迹按接触时间、实体 ID 发出命中，撞墙回调排在最后。
        private void FinishKnockback(BuffInstance buff)
        {
            var motion = buff.Motion;
            var owner = buff.Owner;
            if (motion.Node.OnHit != null)
            {
                var start = owner.Movement.StepStart;
                var circle = new Circle2D(start, buff.Context.Cast.Spec.Ability.Shape.Width / 2);
                foreach (var entity in _entities.Entities)
                {
                    if (entity is not BattleUnit other || other == owner || !other.Life.IsAlive ||
                        !BattleTargetRules.IsEnemy(buff.Context.Caster, other) || motion.Hits.Contains(other.Id)) continue;
                    var target = new Circle2D(other.Movement.StepStart, other.Collision.Radius);
                    var sweep = new Geometry2D.Sweep(circle, owner.Transform.Position - start);
                    var delta = new Geometry2D.WideVector(other.Transform.Position - target.Center);
                    if (sweep.AgainstCircle(target, delta, Geometry2D.Intersects(circle, target), out _))
                        _contacts.Add((sweep.Time, other));
                }
                _contacts.Sort(static (a, b) =>
                {
                    int order = a.Time.CompareTo(b.Time);
                    return order == 0 ? a.Target.Id.Value.CompareTo(b.Target.Id.Value) : order;
                });
                foreach (var contact in _contacts)
                {
                    var target = contact.Target;
                    motion.Hits.Add(target.Id);
                    var origin = buff.Context.Origin;
                    Battle.Events.Add(new BattleEvent(BattleEventType.SkillHit, target.Id, 0, origin.Instigator,
                        origin.ActionSequence, buff.Context.SourceSlot, target.Transform.Position, abilityId: origin.AbilityId));
                    buff.Graph.KnockbackHit(motion.Node.OnHit, target.Id);
                    if (buff.Context.Instance == null) break;
                }
                _contacts.Clear();
            }
            if (buff.Context.Instance == null || !motion.Wall && Battle.Time < buff.End) return;
            if (motion.Wall) buff.Graph.OnWallHit();
            Battle.GetSystem<BattleBuffSystem>().Remove(buff.Id, BuffRemoveReason.Expired);
        }

        private static void Land(AbilityContext cast)
        {
            cast.Instance.Graph.Signal(NodeSignal.Landed);
        }

        protected override void OnUnInit()
        {
            _navigation = null;
            _entities = null;
        }

        public override void FixedTick(in FixedFrameContext context)
        {
            var entities = _entities.Entities;
            for (int i = 0; i < entities.Count; ++i)
            {
                if (entities[i] is BattleUnit unit && unit.Movement.ShouldSimulate)
                {
                    unit.Movement.Advance(unit.Transform, _navigation, unit.Definition.PathingRadius);
                }
            }
            // 全员先确定本步的普通移动，避免冲锋先后顺序覆盖被推者的 StepStart。
            foreach (var entity in entities)
            {
                if (entity is BattleUnit unit && unit.Movement.ShouldSimulate &&
                    unit.Action.Current is { Phase: AbilityPhase.Dashing, CommandSeq: > 0 } action)
                {
                    AdvanceDash(unit, action);
                }
            }
            foreach (var entity in entities)
            {
                if (entity is BattleUnit unit && unit.Controls.Active is { Motion: not null } buff)
                    AdvanceKnockback(buff);
            }
            // 对冲时双方按本步计划轨迹扫掠。先提交全部首击与控制，再决定谁结束冲锋并移除免控。
            foreach (var charge in _charges)
            {
                AdvanceCharge(charge.Cast, charge.End, charge.Last);
            }
            foreach (var charge in _charges)
            {
                if (charge.Cast.DashTarget.IsValid)
                {
                    Battle.GetSystem<BattleSettlementSystem>().FinishContact(charge.Cast);
                }
            }
            _charges.Clear();
            foreach (var buff in _kicks) FinishKnockback(buff);
            _kicks.Clear();
        }
    }
}
