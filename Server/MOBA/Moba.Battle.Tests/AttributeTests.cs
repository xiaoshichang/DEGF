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
    public void FixedRangeRejectsModifiers()
    {
        var s = new BattleScenario("fixed range", 1);
        var a = s.Hero("A", 1, 1001, default);
        s.Setup(a, new(BattleChangeKind.Add, modifier: new(BattleAttributeId.AttackRange, BattleModifierOp.AddBase, 5)));
        Assert.Throws<ArgumentException>(() => s.Run(ScenarioTests.Assets));
    }
}
