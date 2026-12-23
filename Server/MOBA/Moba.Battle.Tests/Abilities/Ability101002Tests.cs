using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "101002")]
public sealed class Ability101002Tests
{
    /// <summary>
    /// <para>意图　验证行云的「截腕」在第 2 技能槽的输入和目标解析，预期配置为扇形。</para>
    /// <para>流程　按住时提交方向 (3, 4)，0.1 秒后松手。</para>
    /// <para>预期结果　按下时锁定单位方向 (0.6, 0.8)，松手后清除按住序号和技能意图。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void HoldDirectionUntilRelease()
    {
        AbilityScenario.VerifyOperation(1010, AbilitySlot.Skill2, 101002, AbilityInputMode.Hold,
            AbilityTargetType.Direction, AbilityIndicatorType.Sector, AbilityOutOfRangePolicy.Reject);
    }
}
