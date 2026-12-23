using Moba.Share.Data;
using static Moba.Battle.BattleOperation;

namespace Moba.Battle.Tests;

public sealed partial class ConflictRuleTests
{
    /// <summary>
    /// <para>意图　验证阶段覆盖、技能通用覆盖与全局默认值的优先级。</para>
    /// <para>流程　为迎锋壁设置通用动作覆盖，编译后比较前摇和按住阶段各列。</para>
    /// <para>预期结果　明确指定的阶段值优先，其余列逐级继承，未配置的蓄力阶段不可用。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void PhaseOverridesCommonOverridesGlobalAndInheritsUnspecifiedCells()
    {
        var rules = BattleRulesConfigLoader.Load(Root);
        var shield = AbilityConfigLoader.Read(AbilityConfigLoader.GetFilePath(100101, Root));
        shield.Conflict.ActionOverrides = new ActionRuleConfig { Move = "Interrupt", Independent = "Allow" };
        Assert.Null(AbilityConfigLoader.Validate(shield));
        var compiled = rules.CompileSkill(shield);
        Assert.Equal(AbilityTag.Defense, compiled.Tags);
        Assert.Equal(BattleIntentConflict.Clear, rules.Intent(BattleIntentKind.Skill)[Move]);
        Assert.Equal(BattleIntentConflict.Keep, compiled.Intent[Move]);
        Assert.Equal(BattleIntentConflict.Replace, compiled.Intent[BasicAttack]);
        Assert.Equal(BattleActionConflict.Reject, rules.Action(AbilityType.Skill, AbilityPhase.Holding).Incoming[Move]);
        Assert.True(compiled.TryGetAction(AbilityPhase.Windup, out var windup));
        Assert.Equal(BattleActionConflict.Interrupt, windup.Incoming[Move]);
        Assert.Equal(BattleExistingMovement.Suspend, windup.ExistingMovement);
        Assert.True(compiled.TryGetAction(AbilityPhase.Holding, out var holding));
        Assert.Equal(BattleActionConflict.Allow, holding.Incoming[Move]);
        Assert.Equal(BattleActionConflict.Allow, holding.Incoming[Independent]);
        Assert.Equal(BattleActionConflict.Reject, holding.Incoming[Skill]);
        Assert.Equal(BattleExistingMovement.Continue, holding.ExistingMovement);
        Assert.False(compiled.TryGetAction(AbilityPhase.Charging, out _));
    }
}
