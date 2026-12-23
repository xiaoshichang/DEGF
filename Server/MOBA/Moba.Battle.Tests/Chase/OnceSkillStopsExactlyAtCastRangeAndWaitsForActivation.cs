using static Moba.Battle.AbilitySlot;

namespace Moba.Battle.Tests;

public sealed partial class ChaseSnapshotTests
{
    /// <summary>
    /// <para>意图　验证单次技能进圈后等待激活。</para>
    /// <para>流程　向 6 米外敌人请求落铡，推进 1 秒后通知技能已激活。</para>
    /// <para>预期结果　英雄在相距 3 米处停步并释放路径，激活后清除意图和锁定。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void OnceSkillStopsExactlyAtCastRangeAndWaitsForActivation()
    {
        var s = new BattleScenario("executioner", 1);
        var a = s.Hero("A", 1, 1005, default);
        var b = s.Hero("B", 6, 1001, new(6, 0));
        var cast = s.At(0).Cast(a, Skill3, b).Expect(BattleCommandResult.Accepted, BattleTargetStatus.RequiresChase);
        s.At(.1m).Check().Equal(a, h => h.Control, BattleMovementControl.Chase);
        s.At(1).Check().Near(a, new(3, 0), 0);
        s.At(1).Check().Equal(a, h => h.Control, BattleMovementControl.None);
        s.At(1).Check().Equal(a, h => h.Corners, 0);
        s.At(1).Check().Equal(a, h => h.Ability?.Slot, Skill3);
        using var run = s.Start(Assets);
        run.Complete();
        var battle = run.Runner.Battle;
        var hero = (BattleHero)battle.GetSystem<BattleEntitySystem>().Entities[0];
        battle.GetSystem<BattleIntentSystem>().OnAbilityActivated(hero, run.Result(cast).Sequence);
        Assert.Null(run.Read(a).Ability);
        Assert.Equal(BattleTarget.None, hero.Intent.LockedTarget);
    }
}
