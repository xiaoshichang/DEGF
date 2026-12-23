using Moba.Share.Data;
using static Moba.Battle.AbilityTargetType;
using static Moba.Share.Data.AbilityInputMode;

namespace Moba.Battle.Tests;

internal static class AbilityScenario
{
    private static readonly BattleConfig Config = new(Path.Combine(AppContext.BaseDirectory, "Data"));

    internal static void VerifyOperation(int heroId, AbilitySlot slot, int id, AbilityInputMode mode,
        AbilityTargetType type, AbilityIndicatorType indicator, AbilityOutOfRangePolicy policy)
    {
        var config = Config.Abilities[id];
        Assert.Equal(mode.ToString(), config.InputMode);
        Assert.Equal(indicator.ToString(), config.IndicatorType);
        var scenario = new BattleScenario($"skill {id}", .1m);
        var actor = scenario.Hero("caster", 1, heroId, default);
        scenario.Hero("ally", 2, 1001, new(-2, 0));
        scenario.Hero("first", 6, 1002, new(2, 0));
        scenario.Hero("second", 7, 1003, new(4, 0));
        var requested = type switch
        {
            Self => BattleTarget.None,
            Direction => BattleTarget.FromDirection(new(3, 4)),
            Point => BattleTarget.FromPoint(new(2, 1)),
            Ally => BattleTarget.FromEntity(new(2)),
            Enemy => BattleTarget.FromEntity(new(6)),
            EnemyPair => BattleTarget.FromEntityPair(new(6), new(7)),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        var resolved = type switch
        {
            Self => BattleTarget.FromEntity(new(1)),
            Direction => BattleTarget.FromDirection(new((FixedPoint).6m, (FixedPoint).8m)),
            _ => requested
        };

        var first = mode switch
        {
            Charge => scenario.At(0).Begin(actor, slot),
            Hold => scenario.At(0).Begin(actor, slot, requested),
            _ => scenario.At(0).Send(actor, BattleCommand.CastAbility(slot, requested))
        };
        var last = mode switch
        {
            Charge => scenario.At(.1m).Release(first, requested),
            Hold => scenario.At(.1m).Release(first),
            _ => first
        };
        var resolvedAction = mode == Charge ? last : first;
        resolvedAction.Expect(BattleCommandResult.Accepted, BattleTargetStatus.Ready);

        using var run = scenario.Start(ScenarioTests.Assets);
        var battle = run.Runner.Battle;
        var hero = (BattleHero)battle.GetSystem<BattleEntitySystem>().Entities[0];
        var spec = hero.Abilities[slot];
        Assert.Equal(id, spec.AbilityId);
        Assert.Equal(slot, spec.Slot);
        Assert.Equal(hero.Id, spec.OwnerId);
        Assert.Equal(AbilityType.Skill, spec.Ability.Type);
        Assert.Equal(AbilityActivationPolicy.Once, spec.Ability.ActivationPolicy);
        Assert.Null(spec.AttackIntervalSeconds);
        Assert.Equal(type, spec.Ability.TargetType);
        Assert.Equal(policy, spec.Ability.OutOfRangePolicy);
        Assert.Equal((FixedPoint)config.CastRange, spec.CastRange);
        Assert.Equal((FixedPoint)config.CastPointSeconds, spec.CastPointSeconds);
        Assert.Equal((FixedPoint)config.CooldownSeconds, spec.Ability.CooldownSeconds);
        Assert.Equal((FixedPoint)config.RechargeSeconds, spec.Ability.RechargeSeconds);
        Assert.Equal(config.MaxCharges, spec.Ability.MaxCharges);
        Assert.Equal(config.ManaCost, spec.Ability.ManaCost);
        Assert.Equal(new AbilityShape((FixedPoint)config.Shape.Radius, (FixedPoint)config.Shape.InnerRadius,
            (FixedPoint)config.Shape.Width, (FixedPoint)config.Shape.AngleDegrees, (FixedPoint)config.Shape.Distance), spec.Ability.Shape);

        var independent = new List<BattleAbilityIntent>();
        battle.GetSystem<BattleIntentSystem>().IndependentRequested += (_, intent) => independent.Add(intent);
        run.Step();
        Assert.Equal(mode is Hold or Charge ? 1u : 0u, hero.Intent.HeldCommandSeq);
        if (mode is Hold or Charge)
        {
            Assert.Equal(BattleCommandType.BeginAbility, run.Read(actor).Ability?.Type);
            Assert.Equal(mode == Charge ? BattleTarget.None : resolved, run.Read(actor).Ability?.Target);
        }
        run.Complete();
        Assert.Equal(resolved, run.Result(resolvedAction).Target?.Target);
        Assert.Equal(0u, hero.Intent.HeldCommandSeq);
        Assert.Equal(type is Enemy or Ally or EnemyPair ? resolved : BattleTarget.None, hero.Intent.LockedTarget);
        if (mode == Toggle)
        {
            Assert.Equal(slot, Assert.Single(independent).Slot);
            Assert.Null(run.Read(actor).Ability);
        }
        else
        {
            Assert.Empty(independent);
            if (mode == Hold) Assert.Null(run.Read(actor).Ability);
            else
            {
                var pending = Assert.IsType<BattleAbilityIntent>(run.Read(actor).Ability);
                Assert.Equal(mode == Charge ? BattleCommandType.ReleaseAbility : BattleCommandType.CastAbility, pending.Type);
                Assert.Equal(slot, pending.Slot);
                Assert.Equal(resolved, pending.Target);
                Assert.Equal(run.Result(last).Sequence, pending.CommandSeq);
            }
        }
        Assert.Equal(hero.Attributes.MaxMana.CurrentValue, hero.Resources.CurrentMana);
    }
}
