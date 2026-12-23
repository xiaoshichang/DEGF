using static Moba.Battle.BattleTargetFailure;

namespace Moba.Battle.Tests;

public sealed partial class TargetingTests
{
    /// <summary>
    /// <para>意图　区分首次搜索范围和已有目标的保留条件。</para>
    /// <para>流程　在搜索边界自动普攻，移动远离后重复攻击，再依次击杀原目标和另一名敌人。</para>
    /// <para>预期结果　出圈后仍保留原序号，死亡不自动转火，新请求可重新选敌，无人可选时报告 NoCandidate。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void SearchBoundaryAndExistingLockHaveDifferentRangeRules()
    {
        var s = new BattleScenario("acquire or retain", .4m);
        var a = s.Hero("A", 1, 1001, default);
        var b = s.Hero("edge", 6, 1002, new(8, 0));
        var c = s.Hero("other", 7, 1002, new((FixedPoint)(-8.0001m), 0));
        s.At(0).Move(a, -127, 0);
        s.At(0).Attack(a).Expect(BattleCommandResult.Accepted, BattleTargetStatus.RequiresChase);
        s.At(.1m).Attack(a);
        s.Throughout(.01m, .1m).Equal(a, h => h.Ability?.Target.EntityId.Value, 6u);
        s.At(.1m).Check().Equal(a, h => h.Ability?.CommandSeq, 2u);
        s.At(.2m).Change(b, new(BattleChangeKind.Damage, 9999));
        s.At(.2m).Check().Equal(a, h => h.Ability.HasValue, false);
        s.At(.2m).Check().Equal(a, h => h.Control, BattleMovementControl.Manual);
        s.At(.3m).Attack(a);
        s.At(.3m).Check().Equal(a, h => h.Ability?.Target.EntityId.Value, 7u);
        s.At(.4m).Change(c, new(BattleChangeKind.Damage, 9999));
        var miss = s.At(.4m).Attack(a).Expect(BattleCommandResult.InvalidTarget, BattleTargetStatus.Invalid);
        using var run = s.Start(ScenarioTests.Assets);
        run.Complete();
        Assert.Equal(NoCandidate, run.Result(miss).Target?.Failure);
        Assert.Null(run.Read(a).Ability);
    }
}
