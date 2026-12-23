using static Moba.Battle.AbilitySlot;

namespace Moba.Battle.Tests;

public sealed partial class CommandIntentTests
{
    /// <summary>
    /// <para>意图　验证独立技能与普攻追击并存。</para>
    /// <para>流程　同一步先请求普攻，再连续两次提交血契并记录独立请求。</para>
    /// <para>预期结果　血契按序号 2、3 交付，普攻仍使用序号 1 继续追击。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void SameStepIndependentOperationsAreDeliveredInOrderWithoutTakingOverAttack()
    {
        var s = new BattleScenario("toggle", .1m);
        var a = s.Hero("fighter", 1, 1005, default);
        var b = s.Hero("enemy", 6, 1001, new(6, 0));
        s.At(0).Attack(a, b);
        s.At(0).Cast(a, Skill2);
        s.At(0).Cast(a, Skill2);
        using var run = s.Start(ScenarioTests.Assets);
        var delivered = new List<(uint, uint, AbilitySlot)>();
        run.Runner.Battle.GetSystem<BattleIntentSystem>().IndependentRequested +=
            (hero, intent) => delivered.Add((hero.Id.Value, intent.CommandSeq, intent.Slot));
        run.Complete();
        Assert.Equal(new[] { (1u, 2u, Skill2), (1u, 3u, Skill2) }, delivered);
        Assert.Equal(1u, run.Read(a).Ability?.CommandSeq);
        Assert.Equal(BattleMovementControl.Chase, run.Read(a).Control);
    }
}
