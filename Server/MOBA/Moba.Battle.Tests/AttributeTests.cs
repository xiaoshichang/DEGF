namespace Moba.Battle.Tests;

public sealed class AttributeTests
{
    [Fact]
    public void AggregatesBaseAndPercentageAndClampsOnRemoval()
    {
        var scenario = new BattleScenario("health", 1);
        var a = scenario.Hero("source", 1, 1001, default);
        var b = scenario.Hero("copy", 2, 1001, new(1, 0));
        var flat = scenario.Setup(a, new(BattleChangeKind.Add, modifier: new(BattleAttributeId.MaxHealth, BattleModifierOp.AddBase, 500)));
        var percent = scenario.Setup(a, new(BattleChangeKind.Add,
            modifier: new(BattleAttributeId.MaxHealth, BattleModifierOp.MultiplyAdditive, (FixedPoint)0.03m)));
        scenario.CheckInitial().Equal(a, h => h.State.MaxHealth, 2214);
        scenario.At(0.1m).Change(a, new(BattleChangeKind.Heal, 2000));
        scenario.At(0.1m).Check().Equal(a, h => h.State.Health, 2214);
        scenario.At(0.2m).Change(a, new(BattleChangeKind.Remove), flat);
        scenario.At(0.2m).Check().Equal(a, h => h.State.Health, 1699);
        scenario.At(0.3m).Change(a, new(BattleChangeKind.Remove), percent);
        scenario.At(0.3m).Check().Equal(a, h => h.State.MaxHealth, 1650);
        scenario.Throughout(0.1m, 1).Equal(b, h => h.State.MaxHealth, 1650);
        scenario.Run(ScenarioTests.Assets);
    }

    [Fact]
    public void AttackRangeAdditionStopsChaseAndRemovalResumesItInReplay()
    {
        var s = new BattleScenario("dynamic attack range", .3m);
        var a = s.Hero("A", 1, 1001, default);
        var b = s.Hero("B", 7, 1002, new(-6, 0));
        s.At(0).Attack(a, b);
        s.At(.1m).Check().Equal(a, h => h.Control, BattleMovementControl.Chase);
        var modifier = new BattleAttributeModifier(BattleAttributeId.AttackRange, BattleModifierOp.AddBase, 5);
        var handle = s.At(.2m).Change(a, new(BattleChangeKind.Add, modifier: modifier));
        s.At(.2m).Check().Equal(a, h => h.Control, BattleMovementControl.None);
        s.At(.3m).Change(a, new(BattleChangeKind.Remove), handle);
        s.At(.3m).Check().Equal(a, h => h.Control, BattleMovementControl.Chase);

        var assets = ScenarioTests.Assets;
        using var bytes = new MemoryStream();
        using (var run = s.Start(assets, bytes)) run.Complete();
        using var file = new BattleReplayFile(new MemoryStream(bytes.ToArray()), assets.Heroes, assets.Map);
        Assert.Equal((FixedPoint)6.9m, file.Seek(6).Heroes[0].Attributes.AttackRange);
        Assert.Equal((FixedPoint)1.9m, file.Seek(9).Heroes[0].Attributes.AttackRange);
        using var replay = new BattleReplayRunner(file);
        replay.Seek(.3m);
    }

    [Fact]
    public void AttackRangeRejectsPercentageModifiers()
    {
        var s = new BattleScenario("invalid range operation", 1);
        var a = s.Hero("A", 1, 1001, default);
        var modifier = new BattleAttributeModifier(BattleAttributeId.AttackRange, BattleModifierOp.MultiplyAdditive, (FixedPoint).1m);
        s.Setup(a, new(BattleChangeKind.Add, modifier: modifier));
        Assert.Throws<ArgumentException>(() => s.Run(ScenarioTests.Assets));
    }
}
