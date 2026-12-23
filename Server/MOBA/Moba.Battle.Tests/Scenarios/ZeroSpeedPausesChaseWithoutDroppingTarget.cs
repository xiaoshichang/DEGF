namespace Moba.Battle.Tests;

public sealed partial class ScenarioTests
{
    /// <summary>
    /// <para>意图　验证零移速只暂停追击，目标死亡才取消。</para>
    /// <para>流程　追击时把移速降至零，撤销减速后击杀目标。</para>
    /// <para>预期结果　暂停时保留追击控制，恢复后继续移动，目标死亡清除意图并报告目标失效。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void ZeroSpeedPausesChaseWithoutDroppingTarget()
    {
        var s = new BattleScenario("scope", 1);
        var a = s.Hero("A", 1, 1001, Origin);
        var b = s.Hero("B", 7, 1002, new(6, 0));
        s.At(0).Attack(a, b);
        var modifier = new BattleAttributeModifier(BattleAttributeId.MoveSpeed, BattleModifierOp.MultiplyCompound, 0);
        var handle = s.At(0.1m).Change(a, new(BattleChangeKind.Add, modifier: modifier));
        s.At(0.1m).Check().Equal(a, h => h.Control, BattleMovementControl.Chase);
        s.At(0.1m).Check().Equal(a, h => h.State.IsMoving, false);
        s.At(0.2m).Change(a, new(BattleChangeKind.Remove), handle);
        s.At(0.2m).Check().Equal(a, h => h.Control, BattleMovementControl.Chase);
        s.At(0.2m).Check().Equal(a, h => h.State.IsMoving, true);
        s.At(0.3m).Change(b, new(BattleChangeKind.Damage, 10000));
        s.At(0.3m).Check().Equal(a, h => h.Ability.HasValue, false);
        s.At(0.3m).Check().Equal(a, h => h.Failure, BattleChaseFailure.TargetInvalid);
        s.Run(Assets);
    }
}
