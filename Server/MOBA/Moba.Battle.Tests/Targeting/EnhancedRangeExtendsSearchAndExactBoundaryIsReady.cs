namespace Moba.Battle.Tests;

public sealed partial class TargetingTests
{
    /// <summary>
    /// <para>意图　验证增程会扩大普攻搜索圈且边界包含在射程内。</para>
    /// <para>流程　让敌人位于 10 米处，先自动攻击，再增加 2 米射程重试，随后撤销。</para>
    /// <para>预期结果　初次搜索失败，增程后目标就绪且无需移动，撤销后沿用原请求开始追击。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void EnhancedRangeExtendsSearchAndExactBoundaryIsReady()
    {
        var s = new BattleScenario("extended range", .2m);
        var a = s.Hero("archer", 1, 1002, default);
        s.Hero("enemy", 6, 1001, new(10, 0));
        s.At(0).Attack(a).Expect(BattleCommandResult.InvalidTarget, BattleTargetStatus.Invalid);
        var source = s.At(.1m).Change(a, new(BattleChangeKind.Add, modifier: new(BattleAttributeId.AttackRange, BattleModifierOp.AddBase, 2)));
        s.At(.1m).Attack(a).Expect(BattleCommandResult.Accepted, BattleTargetStatus.Ready);
        s.At(.1m).Check().Equal(a, h => h.Control, BattleMovementControl.None);
        s.At(.2m).Change(a, new(BattleChangeKind.Remove), source);
        s.At(.2m).Check().Equal(a, h => h.Control, BattleMovementControl.Chase);
        s.At(.2m).Check().Equal(a, h => h.Ability?.CommandSeq, 2u);
        s.Run(ScenarioTests.Assets);
    }
}
