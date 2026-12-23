namespace Moba.Battle.Tests;

public sealed partial class AttributeTests
{
    /// <summary>
    /// <para>意图　验证最大生命的固定加成、百分比加成和撤销顺序。</para>
    /// <para>流程　给磐盾增加 500 点和 3% 生命上限，治疗至满血后依次移除两项修正。</para>
    /// <para>预期结果　生命上限依次为 2214、1699、1650，当前生命随上限收缩，另一名英雄不受影响。</para>
    /// </summary>
    [Trait("Milestone", "M6-02")]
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
}
