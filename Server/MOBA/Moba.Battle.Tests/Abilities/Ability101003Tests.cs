using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "101003")]
public sealed class Ability101003Tests
{
    /// <summary>
    /// <para>意图　验证行云的「过山踢」在第 3 技能槽的输入和目标解析，预期配置为击退路径。</para>
    /// <para>流程　选择 2 米外的敌方英雄 6 并提交单体技能。</para>
    /// <para>预期结果　目标就绪，施法意图和权威锁定都指向敌方英雄 6。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void LockSelectedEnemy()
    {
        AbilityScenario.VerifyOperation(1010, AbilitySlot.Skill3, 101003, AbilityInputMode.SelectTarget,
            AbilityTargetType.Enemy, AbilityIndicatorType.Knockback, AbilityOutOfRangePolicy.Chase);
    }
}
