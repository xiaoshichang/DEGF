using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "100402")]
public sealed class Ability100402Tests
{
    /// <summary>
    /// <para>意图　验证铜壶的「黑市烟幕」在第 2 技能槽的输入和目标解析，预期配置为地面圆形。</para>
    /// <para>流程　提交轮盘选定的射程内落点 (2, 1)。</para>
    /// <para>预期结果　回执和施法意图都保留落点 (2, 1)，不锁定单位。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void ResolveAimedPoint()
    {
        AbilityScenario.VerifyOperation(1004, AbilitySlot.Skill2, 100402, AbilityInputMode.Aim,
            AbilityTargetType.Point, AbilityIndicatorType.GroundCircle, AbilityOutOfRangePolicy.ClampToRange);
    }
}
