using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "100901")]
public sealed class Ability100901Tests
{
    /// <summary>
    /// <para>意图　验证星帷的「碎梦星」在第 1 技能槽的输入和目标解析，预期配置为方向箭头。</para>
    /// <para>流程　提交轮盘瞄准方向 (3, 4)。</para>
    /// <para>预期结果　施法意图保存单位方向 (0.6, 0.8)，不锁定单位。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void ResolveAimedDirection()
    {
        AbilityScenario.VerifyOperation(1009, AbilitySlot.Skill1, 100901, AbilityInputMode.Aim,
            AbilityTargetType.Direction, AbilityIndicatorType.DirectionArrow, AbilityOutOfRangePolicy.Reject);
    }
}
