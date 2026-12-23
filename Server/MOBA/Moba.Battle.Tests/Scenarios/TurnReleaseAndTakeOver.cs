namespace Moba.Battle.Tests;

public sealed partial class ScenarioTests
{
    /// <summary>
    /// <para>意图　验证摇杆和追击之间的控制权切换。</para>
    /// <para>流程　移动中请求普攻，转向后回中，再次起步并回中。</para>
    /// <para>预期结果　转向保留原普攻，首次回中开始追击，再起步清除旧路径与意图，最终保持静止。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void TurnReleaseAndTakeOver()
    {
        var s = new BattleScenario("manual and chase", 1);
        var a = s.Hero("attacker", 1, 1001, Origin);
        var b = s.Hero("enemy", 7, 1002, new(-6, 0));
        s.CheckInitial().Equal(a, h => h.Control, BattleMovementControl.None);
        s.At(0).Move(a, 127, 0);
        s.At(0.2m).Attack(a, b).Expect(BattleCommandResult.Accepted, BattleTargetStatus.RequiresChase);
        s.At(0.3m).Move(a, 125, 10);
        s.Throughout(0.2m, 0.4m).Equal(a, h => h.Control, BattleMovementControl.Manual);
        s.Throughout(0.2m, 0.5m).Equal(a, h => h.Ability?.CommandSeq, 2u);
        s.At(0.5m).ReleaseStick(a);
        s.At(0.5m).Check().Equal(a, h => h.Control, BattleMovementControl.Chase);
        s.At(0.6m).Move(a, 0, 127);
        s.At(0.6m).Check().Equal(a, h => h.Control, BattleMovementControl.Manual);
        s.At(0.6m).Check().Equal(a, h => h.Corners, 0);
        s.At(0.7m).ReleaseStick(a);
        s.Throughout(0.7m, 1).Equal(a, h => h.Control, BattleMovementControl.None);
        s.Throughout(0.6m, 1).Equal(a, h => h.Ability.HasValue, false);
        s.Run(Assets);
        s.Run(Assets);
    }
}
