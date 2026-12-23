namespace Moba.Battle.Tests;

public sealed partial class ChaseSnapshotTests
{
    /// <summary>
    /// <para>意图　验证追击重规划同时受时间和位移约束。</para>
    /// <para>流程　分别让目标持续远离，或先移动 0.48 米、暂停再继续移动。</para>
    /// <para>预期结果　持续移动时第 7 步换路，暂停时第 10 步换路，两种情况下都沿用原普攻序号。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MovingTargetRequiresBothElapsedTimeAndDisplacementForRepath(bool pauseTarget)
    {
        var s = new BattleScenario("repath", .31m);
        var a = s.Hero("actor", 1, 1001, default);
        var b = s.Hero("moving target", 6, 1002, new(6, 0));
        s.At(0).Attack(a, b);
        s.At(0).Move(b, 127, 0);
        if (pauseTarget)
        {
            // 先移动 0.48 米。即使已过 0.2 秒，也尚未达到 0.5 米的阈值。
            s.At(.1m).ReleaseStick(b);
            s.At(.3m).Move(b, 127, 0);
            s.Throughout(.01m, .3m).Equal(a, h => h.PathId, 1UL);
            s.At(.31m).Check().Equal(a, h => h.PathId, 10UL);
        }
        else
        {
            // 连续移动很快超过距离阈值，首次规划满 0.2 秒才允许换路。
            s.Throughout(.01m, .2m).Equal(a, h => h.PathId, 1UL);
            s.Throughout(.21m, .31m).Equal(a, h => h.PathId, 7UL);
        }
        s.Throughout(.01m, .31m).Equal(a, h => h.Ability?.CommandSeq, 1u);
        s.Run(Assets);
    }
}
