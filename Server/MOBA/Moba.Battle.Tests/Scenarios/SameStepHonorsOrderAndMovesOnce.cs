namespace Moba.Battle.Tests;

public sealed partial class ScenarioTests
{
    /// <summary>
    /// <para>意图　区分同一步内移动和普攻的提交顺序。</para>
    /// <para>流程　分别执行先移动再普攻、先普攻再移动，两组均只推进一步。</para>
    /// <para>预期结果　只有先移动的情况保留能力意图，两组都只移动一个步长。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SameStepHonorsOrderAndMovesOnce(bool moveFirst)
    {
        var s = new BattleScenario("order", 0.02m);
        var a = s.Hero("A", 1, 1001, Origin);
        var b = s.Hero("B", 7, 1001, new(-6, 0));
        if (moveFirst) s.At(0).Move(a, 127, 0);
        s.At(0).Attack(a, b);
        if (!moveFirst) s.At(0).Move(a, 127, 0);
        s.At(0.01m).Check().Equal(a, h => h.Ability.HasValue, moveFirst);
        s.At(0.01m).Check().Near(a, new(FixedPoint.FromRatio(65, 300), 0), 0);
        s.Run(Assets);
    }
}
