namespace Moba.Battle.Tests;

public partial class ReplayTests
{
    /// <summary>
    /// <para>意图　验证同步摘要相同时仍能定位模拟内部差异。</para>
    /// <para>流程　交错推进两局，仅在一局第 12 步前添加并移除一项修正。</para>
    /// <para>预期结果　同步摘要始终相同，模拟摘要从第 12 步开始不同，首个差异指向英雄 1 的修正编号。</para>
    /// </summary>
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
}
