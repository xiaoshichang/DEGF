#if DEBUG
using FixedNumerics;
using Moba.Battle;

namespace Moba;

/// <summary>仅用于权威端 GM 回执。查询不改变目标，提交使用正式输入队列。</summary>
internal static class BattleTargetDiagnostics
{
    public static string List(BattleHero hero)
    {
        var query = BattleTargetQuery.BasicAttack(hero);
        var candidates = new List<(long Squared, uint Id, FixedPoint Distance)>();
        foreach (var entity in hero.Battle.GetSystem<BattleEntitySystem>().Entities)
        {
            if (entity is BattleUnit target && BattleTargetRules.TryGetCandidateDistance(hero, target, query, out long squared))
            {
                candidates.Add((squared, target.Id.Value, FixedVector2.Distance(query.Center, target.Transform.Position)));
            }
        }
        candidates.Sort();
        string rows = candidates.Count == 0 ? "NoCandidate"
            : string.Join(", ", candidates.Select(c => $"Entity({c.Id}) Distance={c.Distance}"));
        return $"{DescribeSource(hero)} Candidates=[{rows}]";
    }

    private static string DescribeSource(BattleHero hero) =>
        $"Executor={hero.Id.Value} Hero={hero.Definition.Id} Position={hero.Transform.Position} " +
        $"AttackRange={hero.Abilities[AbilitySlot.BasicAttack].CastRange} AcquireRange={BattleTargetQuery.BasicAttack(hero).Radius}";

    public static string Show(BattleHero hero)
    {
        string header = DescribeSource(hero);
        var move = hero.Intent.MoveIntent;
        var movement = hero.Movement;
        var state = movement.State;
        header += $" MoveIntent=({move.DirectionX},{move.DirectionY}) MovementControl={movement.Control}" +
            $" MovementMode={state.Mode} Animation={hero.Animation.Current.Type} Speed={state.Speed} Blocked={state.IsBlocked}";
        if (movement.Control == BattleMovementControl.Chase)
        {
            header += $" PathId={state.PathID} RemainingCorners={state.RemainingPath.Length} RepathElapsed={movement.RepathElapsed}s";
        }
        if (movement.LastChaseFailure != BattleChaseFailure.None)
        {
            header += $" LastChaseFailure={movement.LastChaseFailure}";
        }
        if (hero.Intent.AbilityIntent is not BattleAbilityIntent intent)
        {
            return header + " Intent=None";
        }
        var spec = hero.Abilities[intent.Slot];
        header += $" CommandSeq={intent.CommandSeq} Slot={intent.Slot} Ability={spec.AbilityId} CastRange={spec.CastRange}";
        if (intent.BeginCommandSeq != 0)
        {
            header += $" BeginSeq={intent.BeginCommandSeq}";
        }
        if (intent.Target.Kind == BattleTargetKind.None)
        {
            return header + " AwaitingRelease";
        }
        var result = hero.Battle.GetSystem<BattleTargetingSystem>().ValidateTarget(hero, spec, intent.Target);
        if (intent.Target.Kind == BattleTargetKind.Point)
        {
            header += $" Requested={intent.Target.Vector}";
        }
        if (intent.Target.Kind == BattleTargetKind.Entity && result.Status != BattleTargetStatus.Invalid)
        {
            var entity = (BattleUnit)hero.Battle.GetSystem<BattleEntitySystem>().GetEntity(intent.Target.EntityId);
            header += $" Target{entity.EntityType}={entity.Definition.Id} Distance={FixedVector2.Distance(hero.Transform.Position, entity.Transform.Position)}";
        }
        return header + " " + Describe(result);
    }

    public static string Describe(BattleTargetResult result)
    {
        if (result.Status == BattleTargetStatus.Invalid)
        {
            return $"Status=Invalid Failure={result.Failure}";
        }
        var target = result.Target;
        string value = target.Kind switch
        {
            BattleTargetKind.Entity => $"Entity({target.EntityId.Value})",
            BattleTargetKind.EntityPair => $"EntityPair({target.EntityId.Value}, {target.SecondEntityId.Value})",
            _ => $"{target.Kind}{target.Vector}"
        };
        return $"Status={result.Status} Target={value}";
    }
}
#endif
