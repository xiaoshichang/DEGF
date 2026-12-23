using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "100203")]
public sealed class Ability100203Tests
{
    /// <summary>
    /// <para>意图　验证风弦的「跃步连弦」在第 3 技能槽的输入和目标解析，预期配置为位移箭头。</para>
    /// <para>流程　提交移动定向操作产生的方向 (3, 4)。</para>
    /// <para>预期结果　施法意图保存单位方向 (0.6, 0.8)，不锁定单位。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void ResolveMovementDirection()
    {
        AbilityScenario.VerifyOperation(1002, AbilitySlot.Skill3, 100203, AbilityInputMode.MoveTap,
            AbilityTargetType.Direction, AbilityIndicatorType.DashArrow, AbilityOutOfRangePolicy.Reject);
    }
}
