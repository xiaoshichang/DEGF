namespace Moba.Battle.Tests;

public sealed partial class ScenarioTests
{
    /// <summary>
    /// <para>意图　验证按住技能可与移动共存且旧操作不能重复收尾。</para>
    /// <para>流程　按下迎锋壁，起步后松开，再使用原开始序号取消。</para>
    /// <para>预期结果　移动中保留按住意图，松手清除意图，过期取消被拒绝。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void HoldPreservesMovementAndRejectsStaleRelease()
    {
        var s = new BattleScenario("hold", 1);
        var a = s.Hero("A", 1, 1001, Origin);
        var begin = s.At(0).Begin(a, AbilitySlot.Skill1, BattleTarget.FromDirection(FixedVector2.UnitX));
        s.At(0.1m).Move(a, 127, 0);
        s.At(0.1m).Check().Equal(a, h => h.Ability.HasValue, true);
        s.At(0.2m).Release(begin);
        s.At(0.3m).Cancel(begin).Expect(BattleCommandResult.StaleOperation);
        s.At(1).Check().Equal(a, h => h.Ability.HasValue, false);
        s.Run(Assets);
    }
}
