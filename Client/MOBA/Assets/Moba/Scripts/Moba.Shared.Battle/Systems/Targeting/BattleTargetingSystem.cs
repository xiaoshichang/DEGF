using System.Collections.Generic;
using FixedNumerics;
using static Moba.Battle.BattleTargetResult;

namespace Moba.Battle
{
    /// <summary>双端只读查询。首次解析可以选择新目标，复核始终保留原目标身份。</summary>
    public sealed class BattleTargetingSystem : BattleSystem
    {
        private BattleEntitySystem _entities;

        protected override void OnInit() => _entities = Battle.GetSystem<BattleEntitySystem>();
        protected override void OnUnInit() => _entities = null;

        public bool TryFindTarget(in BattleTargetQuery query, out BattleEntityId targetId, ICollection<BattleEntityId> excluded = null)
        {
            targetId = default;
            if (!_entities.TryGetEntity(query.SourceId, out var entity) || entity is not BattleUnit source
                || !BattleMovementCodec.InMap(query.Center) || query.Radius < 0
                || query.Relation is not (BattleTargetRelation.Enemy or BattleTargetRelation.Ally))
            {
                return false;
            }

            long best = long.MaxValue;
            var entities = _entities.Entities;
            for (int i = 0; i < entities.Count; i++)
            {
                if (entities[i] is not BattleUnit candidate || excluded?.Contains(candidate.Id) == true
                    || !BattleTargetRules.TryGetCandidateDistance(source, candidate, query, out long distance))
                {
                    continue;
                }
                if (distance < best || (distance == best && candidate.Id.Value < targetId.Value))
                {
                    best = distance;
                    targetId = candidate.Id;
                }
            }
            return targetId.IsValid;
        }

        public BattleTargetResult ResolveTarget(BattleUnit source, AbilitySpec ability, in BattleTarget requested)
        {
            if (ability.Ability.TargetType == AbilityTargetType.Self)
            {
                return requested.Kind == BattleTargetKind.None ? ValidateTarget(source, ability, BattleTarget.FromEntity(source.Id))
                    : Invalid(BattleTargetFailure.InvalidTargetType);
            }

            // 仅在接受输入时归一化，复核已锁定方向时不能再次量化。
            if (ability.Ability.TargetType == AbilityTargetType.Direction && requested.Kind == BattleTargetKind.Direction)
            {
                return requested.IsValid ? Ready(BattleTarget.FromDirection(requested.Vector.Normalized))
                    : Invalid(BattleTargetFailure.InvalidDirection);
            }

            if (ability.Ability.Type != AbilityType.BasicAttack || requested.Kind != BattleTargetKind.None)
            {
                return ValidateTarget(source, ability, requested);
            }

            // 搜索半径只限制首次获取。已锁定的合法目标离开搜索圈后仍可追击。
            if (source.Intent.AbilityIntent is BattleAbilityIntent current && current.Slot == AbilitySlot.BasicAttack)
            {
                var locked = ValidateTarget(source, ability, current.Target);
                if (locked.Status != BattleTargetStatus.Invalid)
                {
                    return locked;
                }
            }
            return TryFindTarget(BattleTargetQuery.BasicAttack(source), out var id)
                ? ValidateTarget(source, ability, BattleTarget.FromEntity(id))
                : Invalid(BattleTargetFailure.NoCandidate);
        }

        public BattleTargetResult ValidateTarget(BattleUnit source, AbilitySpec ability, in BattleTarget target, FixedPoint? pointRange = null)
        {
            var type = ability.Ability.TargetType;
            var policy = ability.Ability.OutOfRangePolicy;
            var position = source.Transform.Position;
            switch (type)
            {
                case AbilityTargetType.Self when target.Kind == BattleTargetKind.Entity && target.EntityId == source.Id:
                    return BattleTargetRules.IsAlive(source) ? Ready(target) : Invalid(BattleTargetFailure.TargetDead);

                case AbilityTargetType.Direction when target.Kind == BattleTargetKind.Direction:
                    return target.IsValid ? Ready(target) : Invalid(BattleTargetFailure.InvalidDirection);

                case AbilityTargetType.Point when target.Kind == BattleTargetKind.Point:
                    if (!target.IsValid)
                    {
                        return Invalid(BattleTargetFailure.InvalidPosition);
                    }
                    var point = target.Vector;
                    var range = pointRange ?? ability.CastRange;
                    if (!BattleTargetRules.IsWithinRange(position, point, range))
                    {
                        if (policy != AbilityOutOfRangePolicy.ClampToRange)
                        {
                            return Invalid(BattleTargetFailure.OutOfRange);
                        }
                        point = FixedVector2.MoveTowards(position, point, range);
                    }
                    if (ability.Ability.Graph?.HasBlink == true)
                    {
                        point = BattleTargetRules.DisplacementEnd(source, point);
                    }
                    if (ability.Ability.Graph?.PlacementSummonIds is { } placements)
                    {
                        var navigation = Battle.GetSystem<BattleNavigationSystem>();
                        foreach (int template in placements)
                        {
                            if (source is not BattleHero owner || !navigation.CanStand(point, owner.Definition.Summons[template].PathingRadius))
                                return Invalid(BattleTargetFailure.InvalidPosition);
                        }
                    }
                    return Ready(BattleTarget.FromPoint(point));

                case AbilityTargetType.Enemy when target.Kind == BattleTargetKind.Entity:
                case AbilityTargetType.Ally when target.Kind == BattleTargetKind.Entity:
                    var relation = type == AbilityTargetType.Ally ? BattleTargetRelation.Ally : BattleTargetRelation.Enemy;
                    var failure = CheckUnit(source, target.EntityId, relation, ability.CastRange);
                    if (failure == BattleTargetFailure.OutOfRange && policy == AbilityOutOfRangePolicy.Chase &&
                        source.Definition.MovementMode == BattleUnitMovementMode.Ground)
                    {
                        return Chase(target);
                    }
                    return failure == BattleTargetFailure.None ? Ready(target) : Invalid(failure);

                case AbilityTargetType.EnemyPair when target.Kind == BattleTargetKind.EntityPair:
                    if (target.EntityId == target.SecondEntityId)
                    {
                        return Invalid(BattleTargetFailure.DuplicateTarget);
                    }
                    var first = CheckUnit(source, target.EntityId, BattleTargetRelation.Enemy, ability.CastRange);
                    if (first != BattleTargetFailure.None)
                    {
                        return Invalid(first);
                    }
                    var second = CheckUnit(source, target.SecondEntityId, BattleTargetRelation.Enemy, ability.CastRange);
                    return second == BattleTargetFailure.None ? Ready(target) : Invalid(second);

                default:
                    return Invalid(BattleTargetFailure.InvalidTargetType);
            }
        }

        // 双选操作尚未凑齐两个目标时，复用正式选敌的单人校验。
        public BattleTargetResult ValidateFirstEnemy(BattleUnit source, AbilitySpec ability, BattleEntityId id)
        {
            var failure = CheckUnit(source, id, BattleTargetRelation.Enemy, ability.CastRange);
            return failure == BattleTargetFailure.None ? Ready(BattleTarget.FromEntity(id)) : Invalid(failure);
        }

        private BattleTargetFailure CheckUnit(BattleUnit source, BattleEntityId id, BattleTargetRelation relation, FixedPoint range)
        {
            if (!_entities.TryGetEntity(id, out var entity) || entity is not BattleUnit target)
            {
                return BattleTargetFailure.TargetNotFound;
            }

            var failure = BattleTargetRules.CheckUnit(source, target, relation, relation == BattleTargetRelation.Ally);
            if (failure != BattleTargetFailure.None)
            {
                return failure;
            }
            return BattleTargetRules.IsWithinRange(source.Transform.Position, target.Transform.Position, range)
                ? BattleTargetFailure.None : BattleTargetFailure.OutOfRange;
        }
    }
}
