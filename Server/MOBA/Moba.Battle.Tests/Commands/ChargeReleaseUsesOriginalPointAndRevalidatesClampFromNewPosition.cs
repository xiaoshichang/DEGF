using static Moba.Battle.AbilitySlot;
using static Moba.Battle.BattleCommandResult;

namespace Moba.Battle.Tests;

public sealed partial class CommandIntentTests
{
    /// <summary>
    /// <para>意图　验证蓄力保留原始落点并按新位置重新限距。</para>
    /// <para>流程　取消首次蓄力，重新按下并尝试用旧序号取消，松手指定 30 米处后移动施法者。</para>
    /// <para>预期结果　旧操作被拒绝，首次有效落点在 16 米处，意图保留原请求，复核时落点随施法者前移。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void ChargeReleaseUsesOriginalPointAndRevalidatesClampFromNewPosition()
    {
        var s = new BattleScenario("charge", .4m);
        var a = s.Hero("gunner", 1, 1007, default);
        var point = BattleTarget.FromPoint(new(30, 0));
        s.At(0).Cast(a, Skill3).Expect(InvalidCommand);
        s.At(0).Begin(a, Skill3, point).Expect(InvalidTarget);
        var begin = s.At(.1m).Begin(a, Skill3);
        s.At(.1m).Cancel(begin);
        s.At(.1m).Release(begin, point).Expect(StaleOperation);
        var next = s.At(.2m).Begin(a, Skill3);
        s.At(.2m).Cancel(begin).Expect(StaleOperation);
        s.At(.2m).Check().Equal(a, h => h.Ability?.BeginCommandSeq, 6u);
        var finish = s.At(.3m).Release(next, point);
        s.At(.4m).Move(a, 127, 0);
        using var run = s.Start(ScenarioTests.Assets);
        run.Complete();
        Assert.Equal(BattleTarget.FromPoint(new(16, 0)), run.Result(finish).Target?.Target);
        var intent = Assert.IsType<BattleAbilityIntent>(run.Read(a).Ability);
        Assert.Equal(point, intent.Target);
        Assert.Equal(run.Result(next).Sequence, intent.BeginCommandSeq);
        Assert.Equal(run.Result(finish).Sequence, intent.CommandSeq);
        var battle = run.Runner.Battle;
        var hero = (BattleHero)battle.GetSystem<BattleEntitySystem>().Entities[0];
        var updated = battle.GetSystem<BattleTargetingSystem>().ValidateTarget(hero, hero.Abilities[Skill3], intent.Target);
        Assert.True(hero.Transform.Position.X > 0);
        Assert.Equal(hero.Transform.Position.X + 16, updated.Target.Vector.X);
    }
}
