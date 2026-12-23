using Moba.Share.Data;
using static Moba.Battle.BattleOperation;

namespace Moba.Battle.Tests;

public sealed partial class ConflictRuleTests
{
    /// <summary>
    /// <para>意图　核对定身、沉默和缴械的限制范围。</para>
    /// <para>流程　分别检查操作类型与位移标签，再组合定身和沉默参与仲裁。</para>
    /// <para>预期结果　定身限制移动和位移，沉默也限制独立技能，缴械拦截普攻，定身加沉默仅允许普攻。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void RootDistinguishesDisplacementAndSilenceAlsoBlocksIndependentSkills()
    {
        var rules = BattleRulesConfigLoader.Load(Root);
        var root = rules.StatusRules.Single(s => s.Status == "Root");
        var silence = rules.StatusRules.Single(s => s.Status == "Silence");
        var disarm = rules.StatusRules.Single(s => s.Status == "Disarm");
        Assert.True(root.Blocks(Move, AbilityTag.None));
        Assert.True(root.Blocks(Skill, AbilityTag.Displacement | AbilityTag.Defense));
        Assert.False(root.Blocks(Skill, AbilityTag.Defense));
        Assert.True(silence.Blocks(Independent, AbilityTag.Toggle));
        Assert.False(silence.Blocks(BasicAttack, AbilityTag.None));
        Assert.True(disarm.Blocks(BasicAttack, AbilityTag.None));
        Assert.False(disarm.Blocks(Skill, AbilityTag.None));
        var pending = rules.Intent(BattleIntentKind.BasicAttack);
        var combined = new[] { root, silence };
        foreach (var operation in Enum.GetValues<BattleOperation>())
        {
            bool blocked = combined.Any(status => status.Blocks(operation, AbilityTag.None));
            var result = BattleCommandArbiter.Resolve(operation, pending, null, blocked, out _, out _);
            Assert.Equal(operation == BasicAttack ? BattleCommandResult.Accepted : BattleCommandResult.ConflictRejected, result);
        }
    }
}
