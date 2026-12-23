#if DEBUG
namespace Moba.Battle.Tests;

public sealed partial class DiagnosticsTests
{
    /// <summary>
    /// <para>意图　验证选敌 GM 只读查询不改变追击。</para>
    /// <para>流程　锁定较远敌人后，查询候选列表和当前追击详情。</para>
    /// <para>预期结果　候选按距离排序并排除圈外单位，原目标、路径和意图保持不变。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-04")]
    public void TargetDiagnosticsListSortedCandidatesAndObserveChaseWithoutRetargeting()
    {
        var scenario = new BattleScenario("target GM", .1m);
        var a = scenario.Hero("A", 1, 1001, default);
        var b = scenario.Hero("locked", 6, 1002, new(6, 0));
        scenario.Hero("closer", 7, 1002, new(-3, 0));
        scenario.Hero("outside", 8, 1002, new(-10, 0));
        scenario.At(0).Attack(a, b);
        using var run = scenario.Start(ScenarioTests.Assets);
        run.Complete();
        var hero = (BattleHero)run.Runner.Battle.GetSystem<BattleEntitySystem>().Entities[0];
        var before = run.Read(a);
        var candidates = BattleTargetDiagnostics.List(hero);
        Assert.Contains("Candidates=[Entity(7)", candidates);
        Assert.Contains("Entity(6)", candidates);
        Assert.DoesNotContain("Entity(8)", candidates);
        var details = BattleTargetDiagnostics.Show(hero);
        Assert.Contains("MovementControl=Chase", details);
        Assert.Contains("Status=RequiresChase Target=Entity(6)", details);
        Assert.Contains($"PathId={before.PathId}", details);
        Assert.Equal(before.Ability, run.Read(a).Ability);
        Assert.Equal(before.PathId, run.Read(a).PathId);
    }
}
#endif
