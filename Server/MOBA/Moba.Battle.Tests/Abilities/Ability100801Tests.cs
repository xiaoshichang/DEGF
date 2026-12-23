using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "100801")]
public sealed class Ability100801Tests
{
    /// <summary>
    /// <para>意图　验证晨钟的「续灯」在第 1 技能槽的输入和目标解析，预期配置为单体锁定。</para>
    /// <para>流程　选择 2 米外的友方英雄 2 并提交单体技能。</para>
    /// <para>预期结果　目标就绪，施法意图和权威锁定都指向友方英雄 2。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void LockSelectedAlly()
    {
        AbilityScenario.VerifyOperation(1008, AbilitySlot.Skill1, 100801, AbilityInputMode.SelectTarget,
            AbilityTargetType.Ally, AbilityIndicatorType.TargetCircle, AbilityOutOfRangePolicy.Reject);
    }
}
