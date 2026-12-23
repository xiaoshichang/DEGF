using Moba.Share.Data;

namespace Moba.Battle.Tests;

public sealed partial class ConflictRuleTests
{
    /// <summary>
    /// <para>意图　确保错误规则在编译前被发现。</para>
    /// <para>流程　依次构造缺失动作行、重复意图行、非法状态优先级、错配阶段和独立技能覆盖。</para>
    /// <para>预期结果　每一种错误都由对应的配置校验入口报告。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void GlobalAndSkillValidationRejectMalformedOverridesBeforeCompilation()
    {
        var rules = BattleRulesConfigLoader.Load(Root);
        rules.ActionRules = rules.ActionRules.Skip(1).ToArray();
        Assert.NotNull(BattleRulesConfigLoader.Validate(rules));
        rules = BattleRulesConfigLoader.Load(Root);
        rules.IntentRules[1].Current = rules.IntentRules[0].Current;
        Assert.NotNull(BattleRulesConfigLoader.Validate(rules));
        rules = BattleRulesConfigLoader.Load(Root);
        rules.StatusRules.Single(row => row.Status == "Stun").Priority = 0;
        Assert.NotNull(BattleRulesConfigLoader.Validate(rules));
        var skill = AbilityConfigLoader.Read(AbilityConfigLoader.GetFilePath(100703, Root));
        skill.Conflict.PhaseOverrides[0].Phase = "Holding";
        Assert.NotNull(AbilityConfigLoader.Validate(skill));
        var toggle = AbilityConfigLoader.Read(AbilityConfigLoader.GetFilePath(100502, Root));
        toggle.Conflict.IntentOverrides = new IntentRuleConfig { Move = "Keep" };
        Assert.NotNull(AbilityConfigLoader.Validate(toggle));
    }
}
