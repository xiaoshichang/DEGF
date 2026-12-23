using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "100803")]
public sealed class Ability100803Tests
{
    /// <summary>
    /// <para>意图　验证晨钟的「归魂旗」在第 3 技能槽的输入和目标解析，预期配置为地面圆形。</para>
    /// <para>流程　提交点选地面产生的射程内落点 (2, 1)。</para>
    /// <para>预期结果　落点保持为 (2, 1)，生成施法意图且不锁定单位。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void ResolveTappedPoint()
    {
        AbilityScenario.VerifyOperation(1008, AbilitySlot.Skill3, 100803, AbilityInputMode.TapPoint,
            AbilityTargetType.Point, AbilityIndicatorType.GroundCircle, AbilityOutOfRangePolicy.ClampToRange);
    }
}
