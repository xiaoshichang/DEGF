using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "100902")]
public sealed class Ability100902Tests
{
    /// <summary>
    /// <para>意图　验证星帷的「牵心」在第 2 技能槽的输入和目标解析，预期配置为单体锁定。</para>
    /// <para>流程　选择 2 米外的敌方英雄 6 并提交单体技能。</para>
    /// <para>预期结果　目标就绪，施法意图和权威锁定都指向敌方英雄 6。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void LockSelectedEnemy()
    {
        AbilityScenario.VerifyOperation(1009, AbilitySlot.Skill2, 100902, AbilityInputMode.SelectTarget,
            AbilityTargetType.Enemy, AbilityIndicatorType.TargetCircle, AbilityOutOfRangePolicy.Reject);
    }
}
