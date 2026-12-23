namespace Moba.Battle.Tests;

public sealed partial class AttributeTests
{
    /// <summary>
    /// <para>意图　限制普攻射程的修正方式。</para>
    /// <para>流程　尝试给磐盾的普攻射程增加 10%。</para>
    /// <para>预期结果　场景执行时抛出参数异常。</para>
    /// </summary>
    [Trait("Milestone", "M6-02")]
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
