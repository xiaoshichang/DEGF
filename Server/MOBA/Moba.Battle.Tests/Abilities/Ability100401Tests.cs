using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "100401")]
public sealed class Ability100401Tests
{
    /// <summary>
    /// <para>意图　验证铜壶的「苦藤瓶」在第 1 技能槽的输入和目标解析，预期配置为地面圆形。</para>
    /// <para>流程　提交轮盘选定的射程内落点 (2, 1)。</para>
    /// <para>预期结果　回执和施法意图都保留落点 (2, 1)，不锁定单位。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void ResolveAimedPoint()
    {
        AbilityScenario.VerifyOperation(1004, AbilitySlot.Skill1, 100401, AbilityInputMode.Aim,
            AbilityTargetType.Point, AbilityIndicatorType.GroundCircle, AbilityOutOfRangePolicy.ClampToRange);
    }
}
