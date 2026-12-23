using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "100903")]
public sealed class Ability100903Tests
{
    /// <summary>
    /// <para>意图　验证星帷的「同命盘」在第 3 技能槽的输入和目标解析，预期配置为双目标连线。</para>
    /// <para>流程　依次选择敌方英雄 6 和 7，提交一条双目标指令。</para>
    /// <para>预期结果　回执、意图和权威锁定都保留先 6 后 7 的顺序。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void PreserveSelectedEnemyOrder()
    {
        AbilityScenario.VerifyOperation(1009, AbilitySlot.Skill3, 100903, AbilityInputMode.SelectPair,
            AbilityTargetType.EnemyPair, AbilityIndicatorType.TargetPair, AbilityOutOfRangePolicy.Reject);
    }
}
