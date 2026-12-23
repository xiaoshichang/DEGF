namespace Moba.Battle.Tests;

public sealed partial class ScenarioTests
{
    /// <summary>
    /// <para>意图　验证等距选敌、重复普攻和入圈截停。</para>
    /// <para>流程　布置两个等距敌人与一名近处友军，连续自动普攻，再尝试攻击友军。</para>
    /// <para>预期结果　锁定编号更小的敌人，非法请求不换目标，进入射程时在横坐标负 4.1 米处停步。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void RepeatedAttackLocksNearestEnemyWithLowestIdAndStopsInRange()
    {
        var s = new BattleScenario("stable target", 1);
        var a = s.Hero("A", 1, 1001, Origin);
        var ally = s.Hero("ally", 2, 1002, new(1, 0));
        s.Hero("right", 7, 1002, new(6, 0));
        s.Hero("left", 6, 1002, new(-6, 0));
        s.At(0).Attack(a);
        s.At(0.2m).Attack(a);
        s.At(0.3m).Attack(a, ally).Expect(BattleCommandResult.InvalidTarget, BattleTargetStatus.Invalid);
        s.Throughout(0.1m, 0.5m).Equal(a, h => h.PathId, 1UL);
        s.Throughout(0.1m, 1).Equal(a, h => h.Ability?.Target.EntityId.Value, 6u);
        s.At(1).Check().Equal(a, h => h.Ability?.CommandSeq, 1u);
        s.Eventually(0.3m, 1).Equal(a, h => h.Control, BattleMovementControl.None);
        s.At(1).Check().Near(a, new((FixedPoint)(-4.1m), 0), 0);
        s.Run(Assets);
    }
}
