using FixedTick;

namespace Moba.Battle.Tests;

public sealed partial class ChaseSnapshotTests
{
    /// <summary>
    /// <para>意图　验证预测端接管追击时的移动与锁定。</para>
    /// <para>流程　还原权威追击快照，先空推一步，再从新基准输入反向摇杆并应用接管快照。</para>
    /// <para>预期结果　预测端不沿路径前进，手动位移与权威一致，收到接管快照后才清除锁定。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void PredictionFreezesAuthoritativeChaseUntilManualTakeoverAndKeepsLockUntilRestore()
    {
        var s = new BattleScenario("predict from chase", .1m);
        var a = s.Hero("local", 1, 1001, default);
        var b = s.Hero("enemy", 6, 1002, new(6, 0));
        s.At(0).Attack(a, b);
        s.At(.1m).Move(a, -127, 0);
        using var bytes = new MemoryStream();
        using (var run = s.Start(Assets, bytes)) run.Complete();
        using var file = new BattleReplayFile(new MemoryStream(bytes.ToArray()), Assets.Heroes, Assets.Map);
        var client = new BattleInstance();
        client.Init(file.Init, Assets.Map, BattleEntitySimulationMode.Proxy, new LocalInput());
        try
        {
            var hero = (BattleHero)client.GetSystem<BattleEntitySystem>().Entities[0];
            hero.SetPredicted(true);
            var first = file.Seek(1);
            client.RestoreFrame(first);
            Assert.Equal(BattleMovementControl.Chase, hero.Movement.Control);
            Assert.Empty(hero.Movement.RemainingPath.ToArray());
            Assert.Null(hero.Intent.AbilityIntent);
            client.FixedTick(new FixedFrameContext(2, BattleInstance.FrameRate));
            Assert.Equal(first.Heroes[0].Position, hero.Transform.Position);
            var second = file.Seek(2);
            Assert.NotEqual(first.Heroes[0].Position, second.Heroes[0].Position);
            client.RestoreFrame(second);
            client.FixedTick(new FixedFrameContext(3, BattleInstance.FrameRate));
            Assert.Equal(BattleMovementControl.Manual, hero.Movement.Control);
            Assert.Equal(BattleTarget.FromEntity(new(6)), hero.Intent.LockedTarget);
            var takeover = file.Seek(3);
            Assert.Equal(takeover.Heroes[0].Position, hero.Transform.Position);
            client.RestoreFrame(takeover);
            Assert.Equal(BattleTarget.None, hero.Intent.LockedTarget);
        }
        finally
        {
            client.UnInit();
        }
    }
}
