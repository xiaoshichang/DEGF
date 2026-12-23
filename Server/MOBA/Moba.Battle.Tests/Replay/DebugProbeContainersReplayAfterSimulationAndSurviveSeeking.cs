#if DEBUG
namespace Moba.Battle.Tests;

public partial class ReplayTests
{
    /// <summary>
    /// <para>意图　验证调试容器修改在模拟后录入并可逐步还原。</para>
    /// <para>流程　依次应用属性探针，录制每步快照，再逐步重演并按索引跳转。</para>
    /// <para>预期结果　每次跳转都得到对应逻辑步，第 4 步的同步值最终未变，差异载荷为空。</para>
    /// </summary>
    [Fact]
    public void DebugProbeContainersReplayAfterSimulationAndSurviveSeeking()
    {
        var scenario = new BattleScenario("probe", 1);
        scenario.Hero("player", 1, 1001, default);
        using var run = scenario.Start(Assets);
        var battle = run.Runner.Battle;
        var hero = (BattleHero)battle.GetSystem<BattleEntitySystem>().Entities[0];
        var encoder = new BattleFrameEncoder(battle);
        using var bytes = new MemoryStream();
        using (var recorder = new BattleRecorder(battle, bytes))
        {
            for (int i = 0; i < BattleAttributeComponent.ProbeSteps; i++)
            {
                run.Step();
                hero.Attributes.ApplyPropertyProbe(i);
                recorder.Probe(hero.Id, i);
                encoder.PrepareFrame();
                recorder.EndFrame(encoder, 10);
            }
        }
        using var file = Open(bytes.ToArray());
        using var replay = new BattleReplayRunner(file);
        while (replay.Current < file.Count)
        {
            replay.Step();
            Assert.Equal((ulong)replay.Current, file.Seek(replay.Current).FrameID);
        }
        Assert.True(file.Read(4).Snapshot.Payload.IsEmpty);
    }
}
#endif
