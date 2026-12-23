namespace Moba.Battle.Tests;

public class ReplayTests
{
    private static BattleAssets Assets => ScenarioTests.Assets;

    private static byte[] Record()
    {
        var scenario = new BattleScenario("replay", 3);
        var hero = scenario.Hero("A", 1, 1001, default);
        var ally = scenario.Hero("B", 2, 1002, new(5, 0));
        var enemy = scenario.Hero("C", 7, 1002, new(-6, 0));
        var handle = scenario.Setup(hero, new(BattleChangeKind.Add, modifier: new(BattleAttributeId.MaxHealth, BattleModifierOp.AddBase, 50)));
        scenario.At(.2m).Attack(hero, enemy);
        scenario.At(.2m).Attack(hero, ally).Expect(BattleCommandResult.InvalidTarget);
        scenario.At(.5m).Change(hero, new(BattleChangeKind.Update, modifier: new(BattleAttributeId.MaxHealth, BattleModifierOp.AddBase, 80)), handle);
        scenario.At(1).Change(hero, new(BattleChangeKind.Remove), handle);
        scenario.At(1.2m).Move(hero, 0, 127);
        scenario.At(2.1m).ReleaseStick(hero);
        using var output = new MemoryStream();
        using (var run = scenario.Start(Assets, output)) run.Complete();
        return output.ToArray();
    }

    private static BattleReplayFile Open(byte[] bytes) => new(new MemoryStream(bytes), Assets.Heroes, Assets.Map);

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

    [Fact]
    public void RejectsIncompatibleIncompleteAndDivergingRecordings()
    {
        var bytes = Record();
        Assert.ThrowsAny<IOException>(() => Open(bytes[..^1]));
        foreach (int index in new[] { 0, 8, 24 })
        {
            bytes[index] ^= 1;
            Assert.Throws<InvalidDataException>(() => Open(bytes));
            bytes[index] ^= 1;
        }
        // MBR1 文件头后是首步记录长度、步号和同步摘要。
        bytes[48 + BattleInitDataCodec.MessageBytes + 8] ^= 1;
        using var file = Open(bytes);
        using var replay = new BattleReplayRunner(file);
        Assert.Contains("step=1", Assert.Throws<InvalidDataException>(replay.Step).Message);
    }

    [Fact]
    public void InterleavedRunsMatchAndUnsyncedModifierCounterIsDiagnosable()
    {
        var scenario = new BattleScenario("digest", 1);
        var hero = scenario.Hero("A", 1, 1001, default);
        using var a = scenario.Start(Assets);
        using var b = scenario.Start(Assets);
        var encA = new BattleFrameEncoder(a.Runner.Battle);
        var encB = new BattleFrameEncoder(b.Runner.Battle);
        for (int step = 1; step <= 30; ++step)
        {
            if (step == 12)
            {
                var entity = (BattleHero)b.Runner.Battle.GetSystem<BattleEntitySystem>().GetEntity(b.Read(hero).Id);
                var handle = entity.Attributes.AddModifiers(new BattleAttributeModifier(BattleAttributeId.MaxHealth, BattleModifierOp.AddBase, 5));
                entity.Attributes.RemoveModifiers(handle);
            }
            a.Step();
            b.Step();
            encA.PrepareFrame();
            encB.PrepareFrame();
            var left = new Dictionary<string, ulong>();
            var right = new Dictionary<string, ulong>();
            var x = BattleStateDigest.Capture(a.Runner.Battle, encA.Encode(BattleFrameSnapshotType.Full).Span, 10, left);
            var y = BattleStateDigest.Capture(b.Runner.Battle, encB.Encode(BattleFrameSnapshotType.Full).Span, 10, right);
            Assert.Equal(x.Sync, y.Sync);
            var diff = StateDifference.First(left, right);
            if (step < 12)
            {
                Assert.Equal(x.Simulation, y.Simulation);
                Assert.Null(diff);
            }
            else
            {
                Assert.NotEqual(x.Simulation, y.Simulation);
                Assert.Equal("Hero[1].LastModifierId", diff?.Field);
            }
        }
    }

#if DEBUG
    [Fact]
    public void ServerGmRecordingPreservesLocalHandlesAndSkipsFailedOperations()
    {
        var scenario = new BattleScenario("GM", 1);
        scenario.Hero("A", 1, 1001, default);
        scenario.Hero("B", 2, 1001, new(2, 0));
        using var run = scenario.Start(Assets);
        var battle = run.Runner.Battle;
        var entities = battle.GetSystem<BattleEntitySystem>().Entities;
        var commands = new BattleAttributeCommands();
        var encoder = new BattleFrameEncoder(battle);
        using var bytes = new MemoryStream();
        using (var recorder = new BattleRecorder(battle, bytes))
        {
            string Execute(int slot, string operation, int value) => commands.Execute((BattleHero)entities[slot], operation,
                value, "1", "MaxHealth", "AddBase", value.ToString(), recorder);
            void Tick()
            {
                run.Step();
                encoder.PrepareFrame();
                recorder.EndFrame(encoder, 10);
            }
            Assert.Contains("Handle=1", Execute(0, "add", 500));
            Assert.Contains("Handle=1", Execute(1, "add", 100));
            Execute(1, "heal", 100);
            Execute(0, "spendMana", 10);
            Assert.Throws<ArgumentException>(() => Execute(1, "spendMana", 99999));
            Tick();
            Execute(0, "update", 200);
            Execute(1, "remove", 0);
            Execute(0, "restoreMana", 5);
            Execute(0, "damage", 60);
            Assert.Throws<ArgumentException>(() => Execute(1, "remove", 0));
            Tick();
        }
        using var file = Open(bytes.ToArray());
        Assert.Equal(4, file.Read(1).Events.Length);
        Assert.Equal(4, file.Read(2).Events.Length);
        var end = file.Seek(2);
        Assert.Equal(1850, end.Heroes[0].MaxHealth);
        Assert.Equal(1590, end.Heroes[0].Health);
        Assert.Equal(395, end.Heroes[0].Mana);
        Assert.Equal(1650, end.Heroes[1].Health);
        using var replay = new BattleReplayRunner(file);
        replay.Step();
        replay.Step();
    }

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
#endif
}
