namespace Moba.Battle.Tests;

public sealed partial class AttributeTests
{
    /// <summary>
    /// <para>意图　验证射程动态变化能暂停和恢复追击。</para>
    /// <para>流程　让磐盾追击 6 米外的敌人，增加 5 米射程后撤销，再解码快照并重演。</para>
    /// <para>预期结果　射程从 1.9 米变为 6.9 米时停步，恢复后继续追击，录像与模拟一致。</para>
    /// </summary>
    [Trait("Milestone", "M6-02")]
    [Fact]
    public void AttackRangeAdditionStopsChaseAndRemovalResumesItInReplay()
    {
        var s = new BattleScenario("dynamic attack range", .3m);
        var a = s.Hero("A", 1, 1001, default);
        var b = s.Hero("B", 7, 1002, new(-6, 0));
        s.At(0).Attack(a, b);
        s.At(.1m).Check().Equal(a, h => h.Control, BattleMovementControl.Chase);
        var modifier = new BattleAttributeModifier(BattleAttributeId.AttackRange, BattleModifierOp.AddBase, 5);
        var handle = s.At(.2m).Change(a, new(BattleChangeKind.Add, modifier: modifier));
        s.At(.2m).Check().Equal(a, h => h.Control, BattleMovementControl.None);
        s.At(.3m).Change(a, new(BattleChangeKind.Remove), handle);
        s.At(.3m).Check().Equal(a, h => h.Control, BattleMovementControl.Chase);

        var assets = ScenarioTests.Assets;
        using var bytes = new MemoryStream();
        using (var run = s.Start(assets, bytes)) run.Complete();
        using var file = new BattleReplayFile(new MemoryStream(bytes.ToArray()), assets.Heroes, assets.Map);
        Assert.Equal((FixedPoint)6.9m, file.Seek(6).Heroes[0].Attributes.AttackRange);
        Assert.Equal((FixedPoint)1.9m, file.Seek(9).Heroes[0].Attributes.AttackRange);
        using var replay = new BattleReplayRunner(file);
        replay.Seek(.3m);
    }
}
