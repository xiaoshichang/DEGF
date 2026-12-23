using static Moba.Battle.AbilitySlot;

namespace Moba.Battle.Tests;

public sealed partial class CommandIntentTests
{
    /// <summary>
    /// <para>意图　验证激活回调只消费匹配的单次意图。</para>
    /// <para>流程　依次激活普攻、提交喝阵，再分别回调旧普攻序号和当前技能序号。</para>
    /// <para>预期结果　重复普攻保留，旧回调不清除新请求，匹配的单次技能回调清除意图。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void ActivationConsumesOnlyMatchingOnceRequestAndKeepsRepeat()
    {
        var s = new BattleScenario("activation", .2m);
        var a = s.Hero("A", 1, 1001, default);
        var b = s.Hero("B", 6, 1002, new(1, 0));
        var attack = s.At(0).Attack(a, b);
        var skill = s.At(.2m).Cast(a, Skill2);
        using var run = s.Start(ScenarioTests.Assets);
        var battle = run.Runner.Battle;
        var intents = battle.GetSystem<BattleIntentSystem>();
        var hero = (BattleHero)battle.GetSystem<BattleEntitySystem>().Entities[0];
        run.Step();
        intents.OnAbilityActivated(hero, run.Result(attack).Sequence);
        Assert.Equal(BasicAttack, run.Read(a).Ability?.Slot);
        run.Complete();
        intents.OnAbilityActivated(hero, run.Result(attack).Sequence);
        Assert.Equal(Skill2, run.Read(a).Ability?.Slot);
        intents.OnAbilityActivated(hero, run.Result(skill).Sequence);
        Assert.Null(run.Read(a).Ability);
    }
}
