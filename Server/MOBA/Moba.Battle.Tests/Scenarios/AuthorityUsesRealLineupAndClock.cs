namespace Moba.Battle.Tests;

public sealed partial class ScenarioTests
{
    /// <summary>
    /// <para>意图　核对权威驱动的时间、装配和对局隔离。</para>
    /// <para>流程　从同一场景启动两局，分别完整执行和推进至 1 秒，检查回蓝和十席能力归属。</para>
    /// <para>预期结果　两局互不推进，1 秒均完成 30 步且法力为 388，倒退被拒绝，各槽归属正确。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void AuthorityUsesRealLineupAndClock()
    {
        var s = new BattleScenario("mana", 1);
        var a = s.Hero("A", 1, 1001, Origin);
        s.Setup(a, new BattleChange(BattleChangeKind.SpendMana, 20));
        s.CheckInitial().Equal(a, h => h.State.Mana, 380);
        s.Throughout(0.01m, 0.96m).Equal(a, h => h.State.Mana, 380);
        s.At(1).Check().Equal(a, h => h.State.Mana, 388);
        using var run = s.Start(Assets);
        using var other = s.Start(Assets);
        run.Complete();
        Assert.Equal(0UL, other.Runner.CurrentFrameID);
        other.Runner.RunUntil(0);
        other.Runner.RunUntil(1);
        Assert.Equal(30UL, other.Runner.CurrentFrameID);
        Assert.Equal(run.Read(a).State.Mana, other.Read(a).State.Mana);
        Assert.Throws<ArgumentOutOfRangeException>(() => other.Runner.RunUntil(0));
        Assert.Equal(10, run.Init.Heroes.Count);
        Assert.All(run.Init.Heroes, hero =>
        {
            var entity = (BattleHero)run.Runner.Battle.GetSystem<BattleEntitySystem>().GetEntity(hero.EntityId);
            foreach (var slot in Enum.GetValues<AbilitySlot>()) Assert.Equal(hero.EntityId, entity.Abilities[slot].OwnerId);
        });
    }
}
