using static Moba.Battle.BattleAttributeId;
using static Moba.Battle.BattleModifierOp;

namespace Moba.Battle.Tests;

public sealed partial class ResourceTests
{
    /// <summary>
    /// <para>意图　验证静止时变速和攻速联动能通过增量快照还原。</para>
    /// <para>流程　英雄停步时减半移速、增加攻速，随后移动并从录像读取两次状态。</para>
    /// <para>预期结果　静止快照包含 3.25 的移速和 0.55 秒攻击间隔，接下来 0.1 秒移动 0.325 米。</para>
    /// </summary>
    [Trait("Milestone", "M6-02")]
    [Fact]
    public void IdleSpeedAndDerivedIntervalSurviveDeltaAndDriveTheNextMovement()
    {
        var s = new BattleScenario("idle stat delta", .2m);
        var a = s.Hero("actor", 1, 1001, default);
        s.At(.1m).Change(a, new(BattleChangeKind.Add, modifier: new(MoveSpeed, MultiplyCompound, (FixedPoint).5m)));
        s.At(.1m).Change(a, new(BattleChangeKind.Add, modifier: new(AttackSpeedBonus, AddBase, 1)));
        s.At(.1m).Check().Equal(a, h => h.Control, BattleMovementControl.None);
        s.At(.11m).Move(a, 127, 0);
        using var bytes = new MemoryStream();
        var assets = ScenarioTests.Assets;
        using (var run = s.Start(assets, bytes)) run.Complete();
        using var file = new BattleReplayFile(new MemoryStream(bytes.ToArray()), assets.Heroes, assets.Map);
        var idle = file.Seek(3);
        Assert.Equal(FixedVector2.Zero, idle.Heroes[0].Position);
        Assert.Equal((FixedPoint)3.25m, idle.Heroes[0].Attributes.MoveSpeed);
        Assert.Equal((FixedPoint).55m, idle.Heroes[0].Attributes.AttackIntervalSeconds);
        Assert.Equal(new FixedVector2((FixedPoint).325m, 0), file.Seek(6).Heroes[0].Position);
    }
}
