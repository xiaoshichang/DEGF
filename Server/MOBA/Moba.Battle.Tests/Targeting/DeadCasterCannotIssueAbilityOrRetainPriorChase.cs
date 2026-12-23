using static Moba.Battle.AbilitySlot;

namespace Moba.Battle.Tests;

public sealed partial class TargetingTests
{
    /// <summary>
    /// <para>意图　验证施法者死亡会终止追击并阻止新技能。</para>
    /// <para>流程　开始追击后在步前扣完生命，同一步尝试施放技能。</para>
    /// <para>预期结果　新请求因执行者无效被拒绝，旧意图和路径被清空，控制来源恢复为空。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void DeadCasterCannotIssueAbilityOrRetainPriorChase()
    {
        var s = new BattleScenario("dead caster", .1m);
        var a = s.Hero("A", 1, 1001, default);
        var b = s.Hero("enemy", 6, 1002, new(6, 0));
        s.At(0).Attack(a, b);
        s.At(.1m).Change(a, new(BattleChangeKind.Damage, 9999));
        s.At(.1m).Cast(a, Skill2).Expect(BattleCommandResult.InvalidExecutor);
        s.At(.1m).Check().Equal(a, h => h.Control, BattleMovementControl.None);
        s.At(.1m).Check().Equal(a, h => h.Ability.HasValue, false);
        s.At(.1m).Check().Equal(a, h => h.Corners, 0);
        s.Run(ScenarioTests.Assets);
    }
}
