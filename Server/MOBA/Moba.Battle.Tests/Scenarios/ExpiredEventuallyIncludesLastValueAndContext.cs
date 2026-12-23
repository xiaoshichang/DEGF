namespace Moba.Battle.Tests;

public sealed partial class ScenarioTests
{
    /// <summary>
    /// <para>意图　验证区间断言超时能给出定位信息。</para>
    /// <para>流程　让英雄始终手动移动，要求其在 0.1 至 0.2 秒内进入追击。</para>
    /// <para>预期结果　第 6 步报告失败，信息包含预期追击、实际手动和最近的移动指令序号。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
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
}
