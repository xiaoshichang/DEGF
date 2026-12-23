using static Moba.Battle.AbilitySlot;
using static Moba.Battle.BattleTargetFailure;

namespace Moba.Battle.Tests;

public sealed partial class TargetingTests
{
    /// <summary>
    /// <para>意图　验证双目标分别校验且共享锁定生命周期。</para>
    /// <para>流程　检查队友、重复、缺失和超距候选，锁定两名合法敌人后击杀第二目标。</para>
    /// <para>预期结果　错误候选返回对应原因，第二目标死亡后整组意图和锁定被清除。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void PairChecksBothUnitsAndDropsWholeLockOnSecondDeath()
    {
        var s = new BattleScenario("pair", .2m);
        var a = s.Hero("caster", 1, 1009, default);
        s.Hero("ally", 2, 1001, new(-2, 0));
        s.Hero("first", 6, 1001, new(8, 0));
        var b = s.Hero("second", 7, 1002, new(3, 0));
        s.Hero("far", 8, 1002, new(-9, 0));
        var pair = BattleTarget.FromEntityPair(new(6), new(7));
        s.At(0).Send(a, BattleCommand.CastAbility(Skill3, pair));
        s.At(.1m).Check().Equal(a, h => h.Ability?.Target, pair);
        s.At(.2m).Change(b, new(BattleChangeKind.Damage, 9999));
        s.At(.2m).Check().Equal(a, h => h.Ability.HasValue, false);
        s.At(.2m).Check().Equal(a, h => h.Failure, BattleChaseFailure.TargetInvalid);
        using var run = s.Start(ScenarioTests.Assets);
        var battle = run.Runner.Battle;
        var hero = (BattleHero)battle.GetSystem<BattleEntitySystem>().Entities[0];
        var targets = battle.GetSystem<BattleTargetingSystem>();
        var skill = hero.Abilities[Skill3];
        Assert.Equal(BattleTargetStatus.Ready, targets.ValidateFirstEnemy(hero, skill, new(6)).Status);
        Assert.Equal(InvalidTeam, targets.ValidateFirstEnemy(hero, skill, new(2)).Failure);
        BattleTargetFailure Check(uint x, uint y) =>
            targets.ResolveTarget(hero, skill, BattleTarget.FromEntityPair(new(x), new(y))).Failure;
        Assert.Equal(DuplicateTarget, Check(6, 6));
        Assert.Equal(InvalidTeam, Check(6, 2));
        Assert.Equal(OutOfRange, Check(8, 6));
        Assert.Equal(OutOfRange, Check(6, 8));
        Assert.Equal(TargetNotFound, Check(6, 99));
        run.Complete();
        Assert.Equal(BattleTarget.None, hero.Intent.LockedTarget);
    }
}
