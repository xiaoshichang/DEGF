namespace Moba.Battle.Tests;

public sealed partial class ScenarioTests
{
    /// <summary>
    /// <para>意图　验证场景启动前的时间轴与预算校验。</para>
    /// <para>流程　换算相邻时刻，再声明重复席位、反向区间、越界操作和单步超量输入。</para>
    /// <para>预期结果　0.2 秒与 0.201 秒分别映射到第 6、7 步，所有非法安排在推进前报错。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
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
}
