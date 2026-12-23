using static Moba.Battle.AbilitySlot;
using static Moba.Battle.BattleTargetFailure;

namespace Moba.Battle.Tests;

public sealed partial class TargetingTests
{
    /// <summary>
    /// <para>意图　验证非法单位目标不会替换已有普攻。</para>
    /// <para>流程　先锁定合法敌人，再按参数表选择错误阵营、自身、未知、死亡或超距单位。</para>
    /// <para>预期结果　回执给出对应失败原因，原普攻的序号和目标均不变。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Theory]
    [InlineData(1003, 2, InvalidTeam)]
    [InlineData(1003, 1, InvalidTeam)]
    [InlineData(1003, 99, TargetNotFound)]
    [InlineData(1003, 6, TargetDead)]
    [InlineData(1003, 7, OutOfRange)]
    [InlineData(1008, 7, InvalidTeam)]
    public void RejectedUnitSelectionReportsTheCauseWithoutReplacingAttack(int heroId, uint targetId, BattleTargetFailure failure)
    {
        var s = new BattleScenario("rejected selection", .1m);
        var a = s.Hero("caster", 1, heroId, default);
        s.Hero("ally", 2, 1002, new(-2, 0));
        var dead = s.Hero("dead", 6, 1002, new(1, 0));
        s.Hero("far", 7, 1002, new((FixedPoint)8.0001m, 0));
        var enemy = s.Hero("enemy", 8, 1002, new(3, 0));
        s.Setup(dead, new(BattleChangeKind.Damage, 10000));
        var first = s.At(0).Attack(a, enemy);
        var rejected = s.At(.1m).Send(a, BattleCommand.CastAbility(Skill1, BattleTarget.FromEntity(new(targetId))))
            .Expect(BattleCommandResult.InvalidTarget, BattleTargetStatus.Invalid);
        using var run = s.Start(ScenarioTests.Assets);
        run.Complete();
        Assert.Equal(failure, run.Result(rejected).Target?.Failure);
        Assert.Equal(run.Result(first).Sequence, run.Read(a).Ability?.CommandSeq);
        Assert.Equal(run.Read(enemy).Id, run.Read(a).Ability?.Target.EntityId);
    }
}
