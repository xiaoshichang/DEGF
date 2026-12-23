namespace Moba.Battle.Tests;

public sealed partial class SyncTests
{
    /// <summary>
    /// <para>意图　验证服务端按到达顺序排队、顺延和清理会话。</para>
    /// <para>流程　令队首晚于后续输入到期，提交超过单步预算的指令，再更换会话并解绑。</para>
    /// <para>预期结果　后续输入不会越过队首，超量部分顺延，旧会话控制被清除，录像保留清理顺序。</para>
    /// </summary>
    [Fact]
    public void ServerOrdersByArrivalDefersOverflowAndClearsPreviousSession()
    {
        var s = new BattleScenario("queue", 1);
        var hero = s.Hero("player", 1, 1001, default);
        using var setup = s.Start(Assets);
        ulong session = 1;
        var id = setup.Read(hero).Id;
        var queue = new PlayerInputQueue(id, current => current == session);
        using var run = new BattleSimulationRunner(setup.Init, Assets.Map, new ServerInput(queue));
        var entity = (BattleHero)run.Battle.GetSystem<BattleEntitySystem>().GetEntity(id);
        using var output = new MemoryStream();
        using (var recorder = new BattleRecorder(run.Battle, output))
        {
            var encoder = new BattleFrameEncoder(run.Battle);
            void Tick(uint expected)
            {
                run.Step();
                encoder.PrepareFrame();
                recorder.EndFrame(encoder, 10);
                Assert.True(queue.TryGetProgress(session, out var seq, out _));
                Assert.Equal(expected, seq);
            }
            queue.Enqueue(1, 1, Move(1, 3, 127, 0));
            for (uint i = 2; i <= BattleInput.MaxCommandsPerFrame + 1; i++) queue.Enqueue(1, 1, Move(i, 1, 0, 127));
            Tick(0);
            Tick(0);
            Tick(BattleInput.MaxCommandsPerFrame);
            Tick(BattleInput.MaxCommandsPerFrame + 1);
            Assert.True(queue.TryGetProgress(1, out _, out var margin));
            Assert.Equal(0, margin);
            Assert.Equal(BattleMovementControl.Manual, entity.Movement.Control);
            queue.Enqueue(1, 5, Move(100, 6, 127, 0));
            session = 2;
            queue.Enqueue(2, 5, Move(1, 6, -127, 0));
            Tick(0);
            Assert.False(queue.TryGetProgress(1, out _, out _));
            Assert.Equal(BattleMovementControl.None, entity.Movement.Control);
            Tick(1);
            Assert.Equal(-127, entity.Intent.MoveIntent.DirectionX);
            run.Battle.GetSystem<BattleIntentSystem>().ClearControl(id);
            Tick(1);
        }
        using var file = new BattleReplayFile(new MemoryStream(output.ToArray()), Assets.Heroes, Assets.Map);
        Assert.Equal(BattleInput.MaxCommandsPerFrame, file.Read(3).Events.Length);
        Assert.Equal(ReplayEventKind.ClearControl, Assert.Single(file.Read(5).Events).Kind);
        Assert.Equal(ReplayEventKind.Unbind, Assert.Single(file.Read(7).Events).Kind);
        using var replay = new BattleReplayRunner(file);
        while (replay.Current < file.Count) replay.Step();
    }
}
