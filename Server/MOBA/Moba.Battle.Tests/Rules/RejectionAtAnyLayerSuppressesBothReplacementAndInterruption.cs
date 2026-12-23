using Moba.Share.Data;
using static Moba.Battle.BattleOperation;

namespace Moba.Battle.Tests;

public sealed partial class ConflictRuleTests
{
    /// <summary>
    /// <para>意图　验证意图、动作和状态的拒绝优先级。</para>
    /// <para>流程　组合三层拒绝条件，分别对同目标和新目标普攻执行仲裁。</para>
    /// <para>预期结果　任一层拒绝都保留旧意图且不打断动作，全部放行时重复普攻保留，新目标普攻替换并打断。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Theory]
    [InlineData(false, false, false, true, BattleCommandResult.Accepted, BattleIntentConflict.Keep, BattleActionConflict.Allow)]
    [InlineData(false, false, false, false, BattleCommandResult.Accepted, BattleIntentConflict.Replace, BattleActionConflict.Interrupt)]
    [InlineData(true, false, false, true, BattleCommandResult.ConflictRejected, BattleIntentConflict.Keep, BattleActionConflict.Allow)]
    [InlineData(false, true, false, true, BattleCommandResult.ConflictRejected, BattleIntentConflict.Keep, BattleActionConflict.Allow)]
    [InlineData(false, false, true, true, BattleCommandResult.ConflictRejected, BattleIntentConflict.Keep, BattleActionConflict.Allow)]
    [InlineData(true, true, true, false, BattleCommandResult.ConflictRejected, BattleIntentConflict.Keep, BattleActionConflict.Allow)]
    public void RejectionAtAnyLayerSuppressesBothReplacementAndInterruption(bool rejectIntent, bool rejectAction, bool blocked, bool same,
        BattleCommandResult result, BattleIntentConflict expectedIntent, BattleActionConflict expectedAction)
    {
        var rules = BattleRulesConfigLoader.Load(Root);
        var pending = rules.Intent(BattleIntentKind.BasicAttack);
        if (rejectIntent)
            pending = new(pending[Move], BattleIntentConflict.Reject, pending[Skill], pending[Independent]);
        var active = rules.Action(rejectAction ? AbilityType.Skill : AbilityType.BasicAttack, AbilityPhase.Windup);
        Assert.Equal(result, BattleCommandArbiter.Resolve(BasicAttack, pending, active, blocked, out var intent, out var action, same));
        Assert.Equal(expectedIntent, intent);
        Assert.Equal(expectedAction, action);
    }
}
