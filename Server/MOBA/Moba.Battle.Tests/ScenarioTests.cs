using FixedTick;

namespace Moba.Battle.Tests;

public sealed class ScenarioTests
{
    internal static readonly BattleAssets Assets = new();
    private static readonly FixedVector2 Origin = FixedVector2.Zero;

    [Fact]
    public void AuthorityUsesRealLineupAndClock()
    {
        var s = new BattleScenario("mana", 1);
        var a = s.Hero("A", 1, 1001, Origin);
        s.Setup(a, new BattleChange(BattleChangeKind.SpendMana, 20));
        s.CheckInitial().Equal(a, h => h.State.Mana, 380);
        s.Throughout(0.01m, 0.96m).Equal(a, h => h.State.Mana, 380);
        s.At(1).Check().Equal(a, h => h.State.Mana, 388);
        using var run = s.Start(Assets);
        using var other = s.Start(Assets);
        run.Complete();
        Assert.Equal(0UL, other.Runner.CurrentFrameID);
        other.Runner.RunUntil(0);
        other.Runner.RunUntil(1);
        Assert.Equal(30UL, other.Runner.CurrentFrameID);
        Assert.Equal(run.Read(a).State.Mana, other.Read(a).State.Mana);
        Assert.Throws<ArgumentOutOfRangeException>(() => other.Runner.RunUntil(0));
        Assert.Equal(10, run.Init.Heroes.Count);
        Assert.All(run.Init.Heroes, hero =>
        {
            var entity = (BattleHero)run.Runner.Battle.GetSystem<BattleEntitySystem>().GetEntity(hero.EntityId);
            foreach (var slot in Enum.GetValues<AbilitySlot>()) Assert.Equal(hero.EntityId, entity.Abilities[slot].OwnerId);
        });
    }

    [Fact]
    public void TurnReleaseAndTakeOver()
    {
        var s = new BattleScenario("manual and chase", 1);
        var a = s.Hero("attacker", 1, 1001, Origin);
        var b = s.Hero("enemy", 7, 1002, new(-6, 0));
        s.CheckInitial().Equal(a, h => h.Control, BattleMovementControl.None);
        s.At(0).Move(a, 127, 0);
        s.At(0.2m).Attack(a, b).Expect(BattleCommandResult.Accepted, BattleTargetStatus.RequiresChase);
        s.At(0.3m).Move(a, 125, 10);
        s.Throughout(0.2m, 0.4m).Equal(a, h => h.Control, BattleMovementControl.Manual);
        s.Throughout(0.2m, 0.5m).Equal(a, h => h.Ability?.CommandSeq, 2u);
        s.At(0.5m).ReleaseStick(a);
        s.At(0.5m).Check().Equal(a, h => h.Control, BattleMovementControl.Chase);
        s.At(0.6m).Move(a, 0, 127);
        s.At(0.6m).Check().Equal(a, h => h.Control, BattleMovementControl.Manual);
        s.At(0.6m).Check().Equal(a, h => h.Corners, 0);
        s.At(0.7m).ReleaseStick(a);
        s.Throughout(0.7m, 1).Equal(a, h => h.Control, BattleMovementControl.None);
        s.Throughout(0.6m, 1).Equal(a, h => h.Ability.HasValue, false);
        s.Run(Assets);
        s.Run(Assets);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SameStepHonorsOrderAndMovesOnce(bool moveFirst)
    {
        var s = new BattleScenario("order", 0.02m);
        var a = s.Hero("A", 1, 1001, Origin);
        var b = s.Hero("B", 7, 1001, new(-6, 0));
        if (moveFirst) s.At(0).Move(a, 127, 0);
        s.At(0).Attack(a, b);
        if (!moveFirst) s.At(0).Move(a, 127, 0);
        s.At(0.01m).Check().Equal(a, h => h.Ability.HasValue, moveFirst);
        s.At(0.01m).Check().Near(a, new(FixedPoint.FromRatio(65, 300), 0), 0);
        s.Run(Assets);
    }

    [Fact]
    public void RepeatedAttackLocksNearestEnemyWithLowestIdAndStopsInRange()
    {
        var s = new BattleScenario("stable target", 1);
        var a = s.Hero("A", 1, 1001, Origin);
        var ally = s.Hero("ally", 2, 1002, new(1, 0));
        s.Hero("right", 7, 1002, new(6, 0));
        s.Hero("left", 6, 1002, new(-6, 0));
        s.At(0).Attack(a);
        s.At(0.2m).Attack(a);
        s.At(0.3m).Attack(a, ally).Expect(BattleCommandResult.InvalidTarget, BattleTargetStatus.Invalid);
        s.Throughout(0.1m, 0.5m).Equal(a, h => h.PathId, 1UL);
        s.Throughout(0.1m, 1).Equal(a, h => h.Ability?.Target.EntityId.Value, 6u);
        s.At(1).Check().Equal(a, h => h.Ability?.CommandSeq, 1u);
        s.Eventually(0.3m, 1).Equal(a, h => h.Control, BattleMovementControl.None);
        s.At(1).Check().Near(a, new((FixedPoint)(-4.1m), 0), 0);
        s.Run(Assets);
    }

    [Fact]
    public void ZeroSpeedPausesChaseWithoutDroppingTarget()
    {
        var s = new BattleScenario("scope", 1);
        var a = s.Hero("A", 1, 1001, Origin);
        var b = s.Hero("B", 7, 1002, new(6, 0));
        s.At(0).Attack(a, b);
        var modifier = new BattleAttributeModifier(BattleAttributeId.MoveSpeed, BattleModifierOp.MultiplyCompound, 0);
        var handle = s.At(0.1m).Change(a, new(BattleChangeKind.Add, modifier: modifier));
        s.At(0.1m).Check().Equal(a, h => h.Control, BattleMovementControl.Chase);
        s.At(0.1m).Check().Equal(a, h => h.State.IsMoving, false);
        s.At(0.2m).Change(a, new(BattleChangeKind.Remove), handle);
        s.At(0.2m).Check().Equal(a, h => h.Control, BattleMovementControl.Chase);
        s.At(0.2m).Check().Equal(a, h => h.State.IsMoving, true);
        s.At(0.3m).Change(b, new(BattleChangeKind.Damage, 10000));
        s.At(0.3m).Check().Equal(a, h => h.Ability.HasValue, false);
        s.At(0.3m).Check().Equal(a, h => h.Failure, BattleChaseFailure.TargetInvalid);
        s.Run(Assets);
    }

    [Fact]
    public void HoldPreservesMovementAndRejectsStaleRelease()
    {
        var s = new BattleScenario("hold", 1);
        var a = s.Hero("A", 1, 1001, Origin);
        var begin = s.At(0).Begin(a, AbilitySlot.Skill1, BattleTarget.FromDirection(FixedVector2.UnitX));
        s.At(0.1m).Move(a, 127, 0);
        s.At(0.1m).Check().Equal(a, h => h.Ability.HasValue, true);
        s.At(0.2m).Release(begin);
        s.At(0.3m).Cancel(begin).Expect(BattleCommandResult.StaleOperation);
        s.At(1).Check().Equal(a, h => h.Ability.HasValue, false);
        s.Run(Assets);
    }

    [Fact]
    public void InvalidSchedulesFailBeforeRunning()
    {
        Assert.Equal(6UL, BattleSimulationRunner.FrameAt(0.2m));
        Assert.Equal(7UL, BattleSimulationRunner.FrameAt(0.201m));
        var s = new BattleScenario("budget", 1);
        var a = s.Hero("A", 1, 1001, Origin);
        Assert.Throws<ArgumentException>(() => s.Hero("B", 1, 1002, Origin));
        Assert.Throws<ArgumentException>(() => s.Eventually(0.5m, 0.1m));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.At(2));
        for (int i = 0; i <= BattleInput.MaxCommandsPerFrame; i++) s.At(0).Move(a, 0, 127);
        Assert.Throws<ArgumentException>(() => s.Start(Assets));
    }

    [Fact]
    public void ExpiredEventuallyIncludesLastValueAndContext()
    {
        var s = new BattleScenario("timeout", 1);
        var a = s.Hero("A", 1, 1001, Origin);
        s.At(0).Move(a, 127, 0);
        s.Eventually(0.1m, 0.2m).Equal(a, h => h.Control, BattleMovementControl.Chase);
        var error = Assert.Throws<ScenarioFailure>(() => s.Run(Assets));
        Assert.Contains("step=6", error.Message);
        Assert.Contains("expected Chase, actual Manual", error.Message);
        Assert.Contains("#1 MoveDirection", error.Message);
    }

    [Fact]
    public void BadSpawnForeignHandleAndCrossRunReferencesAreRejected()
    {
        var bad = new BattleScenario("outside", 1);
        var foreign = bad.Hero("external", 1, 1001, new(1000, 0));
        Assert.Throws<InvalidOperationException>(() => bad.Start(Assets));
        var s = new BattleScenario("scope", 1);
        var a = s.Hero("A", 1, 1001, default);
        var b = s.Hero("B", 2, 1001, new(2, 0));
        var handle = s.Setup(a, new(BattleChangeKind.Add, modifier: new(BattleAttributeId.MaxHealth, BattleModifierOp.AddBase, 50)));
        using var valid = s.Start(Assets);
        s.At(.1m).Change(b, new(BattleChangeKind.Remove), handle);
        Assert.Throws<ArgumentException>(() => s.Start(Assets));
        s.At(.2m).Attack(a, foreign);
        Assert.Throws<ArgumentException>(() => s.Start(Assets));
        valid.Complete();
        Assert.Equal(1700, valid.Read(a).State.MaxHealth);
    }
}
