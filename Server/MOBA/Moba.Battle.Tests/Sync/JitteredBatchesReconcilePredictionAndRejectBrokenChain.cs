using FixedTick;

namespace Moba.Battle.Tests;

public sealed partial class SyncTests
{
    private sealed class PredictionInput(BattleEntityId id) : BattleSystem
    {
        public override void FixedTick(in FixedFrameContext context)
        {
            // 本地提前转向，两步后服务器才收到。恢复基准后重放尚未确认的转向。
            if (context.FrameID == 3)
                Battle.GetSystem<BattleIntentSystem>().ProcessInput(id, Move(2, 3, 0, 127));
        }
    }

    /// <summary>
    /// <para>意图　验证快照抖动下的预测校正与断链检测。</para>
    /// <para>流程　本地提前转向，按不均匀批次交付权威快照，恢复基准后重放未确认操作。</para>
    /// <para>预期结果　跳步和重复差异被拒绝，代理跟随最新权威位置，预测重算后与同一步权威位置一致。</para>
    /// </summary>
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
