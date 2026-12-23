using FixedTick;

namespace Moba.Battle.Tests;

public sealed class SyncTests
{
    private static BattleAssets Assets => ScenarioTests.Assets;

    private static BattleInput Move(uint seq, ulong target, sbyte x, sbyte y)
    {
        if (!BattleCommandCodec.TryEncode(seq, target, BattleCommand.MoveDirection(x, y), out _, out var input))
            throw new InvalidOperationException();
        return input;
    }

    private sealed class ServerInput(PlayerInputQueue queue) : BattleSystem
    {
        public override void FixedTick(in FixedFrameContext context) => queue.Process(context, Battle.GetSystem<BattleIntentSystem>());
    }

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

    private sealed class PredictionInput(BattleEntityId id) : BattleSystem
    {
        public override void FixedTick(in FixedFrameContext context)
        {
            // 本地提前转向，两步后服务器才收到。恢复基准后重放尚未确认的转向。
            if (context.FrameID == 3)
                Battle.GetSystem<BattleIntentSystem>().ProcessInput(id, Move(2, 3, 0, 127));
        }
    }

    [Fact]
    public void JitteredBatchesReconcilePredictionAndRejectBrokenChain()
    {
        var s = new BattleScenario("prediction", 1);
        var actor = s.Hero("local", 1, 1001, default);
        var other = s.Hero("proxy", 2, 1002, new(5, 0));
        s.At(0).Move(actor, 127, 0);
        s.At(.15m).Move(actor, 0, 127);
        s.At(0).Move(other, 0, 127);
        using var bytes = new MemoryStream();
        using (var run = s.Start(Assets, bytes)) run.Complete();
        using var file = new BattleReplayFile(new MemoryStream(bytes.ToArray()), Assets.Heroes, Assets.Map);
        var client = new BattleInstance();
        var id = file.Init.Heroes[0].EntityId;
        client.Init(file.Init, Assets.Map, BattleEntitySimulationMode.Proxy, new PredictionInput(id));
        try
        {
            var codec = new BattleFrameStateCodec(client);
            var local = (BattleHero)client.GetSystem<BattleEntitySystem>().Entities[0];
            var proxy = (BattleHero)client.GetSystem<BattleEntitySystem>().Entities[1];
            local.SetPredicted(true);
            var baseline = file.Seek(1);
            Assert.False(codec.TryDecode(file.Read(3).Snapshot, baseline, new BattleFrameState()));
            Assert.False(codec.TryDecode(file.Read(2).Snapshot, file.Seek(2), new BattleFrameState()));
            void Advance(ulong end)
            {
                while (client.CurrentFrameID < end)
                    client.FixedTick(new FixedFrameContext(client.CurrentFrameID + 1, BattleInstance.FrameRate));
            }
            client.ApplyProxyState(baseline);
            client.RestoreFrame(baseline);
            Advance(6);
            var ahead = local.Transform.Position;
            Assert.NotEqual(file.Seek(6).Heroes[0].Position, ahead);
            foreach (int arrived in new[] { 2, 5, 6, 10, 18, 25, 30 })
            {
                while (baseline.FrameID < (ulong)arrived)
                {
                    var next = new BattleFrameState();
                    Assert.True(codec.TryDecode(file.Read((int)baseline.FrameID + 1).Snapshot, baseline, next));
                    baseline = next;
                }
                client.ApplyProxyState(baseline);
                Assert.Equal(baseline.Heroes[1].Position, proxy.Transform.Position);
                client.RestoreFrame(baseline);
                Assert.Equal(baseline.Heroes[0].Position, local.Transform.Position);
                ulong target = (ulong)Math.Min(30, Math.Max(6, arrived + 2));
                Advance(target);
                var expected = arrived == 2 ? ahead : file.Seek((int)target).Heroes[0].Position;
                Assert.Equal(expected, local.Transform.Position);
            }
        }
        finally
        {
            client.UnInit();
        }
    }
}
