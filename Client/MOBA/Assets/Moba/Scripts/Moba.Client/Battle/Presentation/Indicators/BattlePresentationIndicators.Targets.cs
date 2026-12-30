using Moba.Battle;
using Moba.Share.Data;
using UnityEngine;

namespace Moba.Client
{
    internal sealed partial class BattlePresentationIndicators
    {
        private static readonly Color Enemy = new(1, .19f, .18f);
        private static readonly Color Ally = new(.14f, 1, .49f);
        internal BattleTarget Targets { get; private set; }
        internal string TargetCaption { get; private set; }
        internal float RemainingDistance { get; private set; }

        private void ClearTargets()
        {
            Targets = default;
            TargetCaption = null;
            RemainingDistance = 0;
        }

        // 脚底标记和头顶提示共用同一次目标选择，候选和待确认目标不会改写意图。
        private void DrawTargets(BattleAbilityInputController input, in BattleAbilityPreview preview, ClientBattleFrameStateSync sync)
        {
            var source = input.Hero;
            var state = preview.State;
            var locked = source.Intent.LockedTarget;
            var pending = input.Pending;
            var candidate = preview.Requested;
            var first = state.FirstTarget;
            if (first.IsValid && candidate.Kind != BattleTargetKind.EntityPair)
            {
                candidate = BattleTarget.FromEntity(first);
            }

            if (state.Phase == BattleAbilityInputPhase.SelectingTarget)
            {
                Candidates(source, preview.Spec, candidate, pending, locked);
            }
            bool busy = state.Phase != BattleAbilityInputPhase.Idle || pending.EntityId.IsValid;
            Locked(source, locked, candidate, pending, busy, sync);
            Pending(source, pending, candidate);
            Selected(source, candidate, preview);
        }

        private void Candidates(BattleHero source, AbilitySpec spec, BattleTarget candidate, BattleTarget pending, BattleTarget locked)
        {
            var entities = source.Battle.GetSystem<BattleEntitySystem>().Entities;
            var targeting = source.Battle.GetSystem<BattleTargetingSystem>();
            for (int i = 0; i < entities.Count; i++)
            {
                if (entities[i] is not BattleUnit hero || !_entities.TryView(hero.Id, out _) || Contains(candidate, hero.Id) || Contains(pending, hero.Id)
                    || Contains(locked, hero.Id))
                {
                    continue;
                }
                var result = spec.Ability.TargetType == AbilityTargetType.EnemyPair
                    ? targeting.ValidateFirstEnemy(source, spec, hero.Id)
                    : targeting.ValidateTarget(source, spec, BattleTarget.FromEntity(hero.Id));
                if (result.Status == BattleTargetStatus.Invalid)
                {
                    continue;
                }
                var tint = result.Status == BattleTargetStatus.RequiresChase ? Chase : Team(source, hero);
                Ring(Position(hero), .9f, Fade(tint, .48f), .065f, true);
            }
        }

        private void Locked(BattleHero source, BattleTarget locked, BattleTarget candidate, BattleTarget pending,
            bool busy, ClientBattleFrameStateSync sync)
        {
            if (!TryResolve(source, locked, out var target, out var other)
                || !sync.TryGetFrame(sync.LastAppliedServerFrameID, out var frame))
            {
                return;
            }

            // 距离和控制权取同一权威帧，绘制时才取插值后的模型位置。
            var spec = source.Abilities[source.Intent.LockedSlot];
            ref readonly var local = ref frame.Heroes[_entities.LocalHero.Slot];
            var destination = target.Transform.Position;
            if (target is BattleHero hero) destination = frame.Heroes[hero.Seat.SeatId - 1].Position;
            else if (frame.World.TrySummon(target.Id.Value, out var unit)) destination = unit.Position;
            bool outside = spec.Ability.OutOfRangePolicy == AbilityOutOfRangePolicy.Chase
                && !BattleTargetRules.IsWithinRange(local.Position, destination, spec.CastRange);
            var color = outside ? Chase : Team(source, target);
            if (busy)
            {
                color = Fade(color, .45f);
            }
            if (!Contains(candidate, target.Id) && !Contains(pending, target.Id))
            {
                Lock(Position(target), color);
            }
            if (other != null && !Contains(candidate, other.Id) && !Contains(pending, other.Id))
            {
                Lock(Position(other), color);
            }
            if (busy)
            {
                return;
            }
            Targets = locked;
            TargetCaption = "LOCKED";
            if (outside)
            {
                bool chase = local.Movement.Control == BattleMovementControl.Chase;
                TargetCaption = chase ? "CHASE {0:1}m" : "FAR {0:1}m";
                RemainingDistance = Mathf.Max(0, BattlePresentationPose.ToWorld(destination - local.Position).magnitude - spec.CastRange.ToFloat());
                if (chase)
                {
                    Dashes(_entities.LocalHero.Pose.Position, Position(target), Fade(color, .75f));
                }
            }
            if (other != null)
            {
                Line(Position(target), Position(other), .08f, color);
            }
        }

        private void Pending(BattleHero source, BattleTarget pending, BattleTarget candidate)
        {
            if (!TryResolve(source, pending, out var target, out var other))
            {
                return;
            }
            var color = Fade(Team(source, target), .72f);
            if (!Contains(candidate, target.Id))
            {
                Ring(Position(target), .98f, color, .11f, true);
            }
            if (other != null && !Contains(candidate, other.Id))
            {
                Ring(Position(other), .98f, color, .11f, true);
            }
            if (candidate.EntityId.IsValid)
            {
                return;
            }
            Targets = pending;
            TargetCaption = "PENDING";
            if (other != null)
            {
                Dashes(Position(target), Position(other), color);
            }
        }

        private void Selected(BattleHero source, BattleTarget candidate, in BattleAbilityPreview preview)
        {
            if (!TryResolve(source, candidate, out var target, out var other))
            {
                return;
            }
            var state = preview.State;
            var first = state.FirstTarget;
            bool invalid = preview.Invalid || state.IsCancelling;
            bool chaseCandidate = preview.Result.Status == BattleTargetStatus.RequiresChase;
            var tint = invalid ? Invalid : chaseCandidate ? Chase : Team(source, target);
            Targets = candidate;
            TargetCaption = invalid ? "INVALID" : chaseCandidate ? "FAR" : "TARGET";
            if (first.IsValid)
            {
                Ring(Position(target), .95f, Team(source, target), .12f, true);
                TargetCaption = "1 / 2";
                if (other == null)
                {
                    return;
                }
                if (other != target)
                {
                    Dashes(Position(target), Position(other), tint);
                }
                else
                {
                    Targets = BattleTarget.FromEntity(first);
                }
                target = other;
            }
            var p = Position(target);
            for (int i = 0; i < 4; ++i)
            {
                Arc(p, Quaternion.Euler(0, 45 + i * 90, 0) * Vector3.forward, 52, .93f, 1.06f, tint);
            }
            if (invalid)
            {
                Cross(p, tint, true);
            }
        }

        private static bool Contains(in BattleTarget t, BattleEntityId id) => t.EntityId == id || t.SecondEntityId == id;
        private static Color Team(BattleHero source, BattleUnit target) => BattleTargetRules.IsAlly(source, target) ? Ally : Enemy;
        private Vector3 Position(BattleUnit hero) => _entities.Get(hero.Id).Pose.Position;

        private bool TryResolve(BattleHero source, in BattleTarget t, out BattleUnit first, out BattleUnit second)
        {
            first = second = null;
            if (!t.EntityId.IsValid)
            {
                return false;
            }
            var entities = source.Battle.GetSystem<BattleEntitySystem>();
            bool Find(BattleEntityId id, out BattleUnit hero)
            {
                hero = entities.TryGetEntity(id, out var entity) ? entity as BattleUnit : null;
                return hero != null && _entities.TryView(id, out _) && BattleTargetRules.IsVisible(source, hero) && BattleTargetRules.IsSelectable(hero);
            }
            return Find(t.EntityId, out first) && (!t.SecondEntityId.IsValid || Find(t.SecondEntityId, out second));
        }

        private void Lock(Vector3 p, Color color)
        {
            Ring(p, .98f, color, .095f);
            var d = Vector3.forward;
            for (int i = 0; i < 4; ++i)
            {
                Tip(p + d * .98f, -d, .26f, color);
                d = Right(d);
            }
        }
    }
}
