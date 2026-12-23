#if DEBUG
namespace Moba.Battle.Tests;

public partial class ReplayTests
{
    /// <summary>
    /// <para>意图　验证 GM 录像按英雄区分同号句柄且只记录成功操作。</para>
    /// <para>流程　给两名英雄添加修正，执行更新、移除、资源修改及故意失败的命令，再重演两步。</para>
    /// <para>预期结果　每步仅有四个有效事件，属性和资源结果分别正确，两步重演通过。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-03")]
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
}
#endif
