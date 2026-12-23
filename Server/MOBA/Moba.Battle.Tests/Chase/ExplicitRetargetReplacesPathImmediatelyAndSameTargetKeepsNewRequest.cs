namespace Moba.Battle.Tests;

public sealed partial class ChaseSnapshotTests
{
    /// <summary>
    /// <para>意图　验证显式换目标和重复普攻的路径处理。</para>
    /// <para>流程　先向右追击，随后明确指定左侧敌人，再提交自动普攻。</para>
    /// <para>预期结果　立即转向左侧，重复普攻保留第二条请求和新路径。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void ExplicitRetargetReplacesPathImmediatelyAndSameTargetKeepsNewRequest()
    {
        var s = new BattleScenario("retarget", .1m);
        var a = s.Hero("A", 1, 1001, default);
        var b = s.Hero("right", 6, 1002, new(6, 0));
        var c = s.Hero("left", 7, 1002, new(-6, 0));
        s.At(0).Attack(a, b);
        s.At(.01m).Check().Equal(a, h => h.Position.X > 0, true);
        s.At(.05m).Attack(a, c);
        s.At(.1m).Attack(a);
        s.Throughout(.05m, .1m).Equal(a, h => h.PathId, 2UL);
        s.Throughout(.05m, .1m).Equal(a, h => h.Ability?.CommandSeq, 2u);
        s.At(.1m).Check().Equal(a, h => h.Position.X < 0, true);
        s.At(.1m).Check().Equal(a, h => h.Ability?.Target.EntityId.Value, 7u);
        s.Run(Assets);
    }
}
