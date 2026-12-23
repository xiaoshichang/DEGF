using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "101001")]
public sealed class Ability101001Tests
{
    /// <summary>
    /// <para>意图　验证行云的「换步拳」在第 1 技能槽的输入和目标解析，预期配置为位移箭头。</para>
    /// <para>流程　提交移动定向操作产生的方向 (3, 4)。</para>
    /// <para>预期结果　施法意图保存单位方向 (0.6, 0.8)，不锁定单位。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void ResolveMovementDirection()
    {
        AbilityScenario.VerifyOperation(1010, AbilitySlot.Skill1, 101001, AbilityInputMode.MoveTap,
            AbilityTargetType.Direction, AbilityIndicatorType.DashArrow, AbilityOutOfRangePolicy.Reject);
    }
}
