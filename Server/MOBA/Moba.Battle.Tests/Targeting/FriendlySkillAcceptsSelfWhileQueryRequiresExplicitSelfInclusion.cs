using static Moba.Battle.AbilitySlot;

namespace Moba.Battle.Tests;

public sealed partial class TargetingTests
{
    /// <summary>
    /// <para>意图　区分友方技能自选与范围查询的自身过滤。</para>
    /// <para>流程　对本人施放友方技能，再分别查询包含和排除自身的友军。</para>
    /// <para>预期结果　技能允许选自己，普通查询只返回队友，显式包含自身时零半径也能找到本人。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void FriendlySkillAcceptsSelfWhileQueryRequiresExplicitSelfInclusion()
    {
        var s = new BattleScenario("ally query", .1m);
        var a = s.Hero("healer", 1, 1008, default);
        var ally = s.Hero("ally", 2, 1002, new(-3, 0));
        s.Hero("enemy", 6, 1001, new(1, 0));
        s.At(0).Cast(a, Skill1, a).Expect(BattleCommandResult.Accepted, BattleTargetStatus.Ready);
        using var run = s.Start(ScenarioTests.Assets);
        var targets = run.Runner.Battle.GetSystem<BattleTargetingSystem>();
        var self = run.Read(a).Id;
        Assert.True(targets.TryFindTarget(new(self, default, 3, BattleTargetRelation.Ally), out var other));
        Assert.Equal(run.Read(ally).Id, other);
        Assert.True(targets.TryFindTarget(new(self, default, 0, BattleTargetRelation.Ally, true), out var included));
        Assert.Equal(self, included);
        Assert.False(targets.TryFindTarget(new(self, default, 0, BattleTargetRelation.Ally), out _));
        run.Complete();
        Assert.Equal(self, run.Read(a).Ability?.Target.EntityId);
    }
}
