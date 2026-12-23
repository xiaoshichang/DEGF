namespace Moba.Battle.Tests;

public sealed partial class SyncTests
{
    /// <summary>
    /// <para>意图　验证业务拒绝也推进累计确认。</para>
    /// <para>流程　先提交攻击友军，再提交相同序号的反向移动和下一序号的正向移动。</para>
    /// <para>预期结果　首步确认序号 1 且保持静止，次步确认序号 2 并向前移动，友军位置不变。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-03")]
    [Trait("Milestone", "M6-04")]
    public void RejectedAttackIsAcknowledgedOnceAndDoesNotBlockTheNextMovement()
    {
        var s = new BattleScenario("rejected FIFO", .1m);
        var actor = s.Hero("player", 1, 1001, default);
        var ally = s.Hero("ally", 2, 1002, new(-3, 0));
        using var setup = s.Start(Assets);
        var queue = new PlayerInputQueue(setup.Read(actor).Id, id => id == 1);
        using var run = new BattleSimulationRunner(setup.Init, Assets.Map, new ServerInput(queue));
        var hero = (BattleHero)run.Battle.GetSystem<BattleEntitySystem>().Entities[0];
        var invalid = BattleCommand.CastAbility(AbilitySlot.BasicAttack, BattleTarget.FromEntity(setup.Read(ally).Id));
        Assert.True(BattleCommandCodec.TryEncode(1, 1, invalid, out _, out var attack));
        queue.Enqueue(1, 1, attack);
        queue.Enqueue(1, 1, Move(1, 1, -127, 0));
        queue.Enqueue(1, 1, Move(2, 2, 127, 0));
        run.Step();
        Assert.True(queue.TryGetProgress(1, out var ack, out _));
        Assert.Equal(1u, ack);
        Assert.Null(hero.Intent.AbilityIntent);
        Assert.Equal(FixedVector2.Zero, hero.Transform.Position);
        run.Step();
        Assert.True(queue.TryGetProgress(1, out ack, out _));
        Assert.Equal(2u, ack);
        Assert.True(hero.Transform.Position.X > 0);
        var other = (BattleHero)run.Battle.GetSystem<BattleEntitySystem>().Entities[1];
        Assert.Equal(ally.Position, other.Transform.Position);
    }
}
