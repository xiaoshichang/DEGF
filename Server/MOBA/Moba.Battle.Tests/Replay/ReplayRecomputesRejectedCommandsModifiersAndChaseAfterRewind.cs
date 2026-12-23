namespace Moba.Battle.Tests;

public partial class ReplayTests
{
    /// <summary>
    /// <para>意图　验证逻辑回放倒退后能从开局重演。</para>
    /// <para>流程　录制追击、无效攻击和属性修正，检查快照索引，再快进、倒退、单步并重演至结束。</para>
    /// <para>预期结果　拒绝回执、生命上限变化与末步位置均吻合，越界跳转报错。</para>
    /// </summary>
    [Fact]
    public void ReplayRecomputesRejectedCommandsModifiersAndChaseAfterRewind()
    {
        using var file = Open(Record());
        Assert.Equal(90, file.Count);
        Assert.Equal(ReplayEventKind.Change, Assert.Single(file.Read(1).Events).Kind);
        Assert.Equal(BattleCommandResult.InvalidTarget, file.Read(6).Events[1].Result);
        Assert.True(file.Read(2).Snapshot.Payload.IsEmpty);
        Assert.Equal(BattleFrameSnapshotType.Full, file.Read(61).Snapshot.Type);
        Assert.Equal(BattleFrameSnapshotType.Delta, file.Read(60).Snapshot.Type);
        Assert.Equal(1700, file.Seek(14).Heroes[0].MaxHealth);
        Assert.Equal(1730, file.Seek(29).Heroes[0].MaxHealth);
        Assert.Equal(new[] { 1, 6, 15, 30, 36, 63 }, file.EventSteps);
        Assert.Equal(1650, file.Seek(30).Heroes[0].MaxHealth);
        using var replay = new BattleReplayRunner(file);
        replay.Seek(3);
        replay.Seek(.2m);
        Assert.Equal(6, replay.Current);
        replay.Step();
        Assert.Equal(7, replay.Current);
        replay.Seek(3);
        var hero = (BattleHero)replay.Battle.GetSystem<BattleEntitySystem>().Entities[0];
        Assert.Equal(file.Seek(90).Heroes[0].Position, hero.Transform.Position);
        Assert.Throws<ArgumentOutOfRangeException>(() => replay.Seek(4));
    }
}
