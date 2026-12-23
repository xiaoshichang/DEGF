using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "100101")]
public sealed class Ability100101Tests
{
    /// <summary>
    /// <para>意图　验证磐盾的「迎锋壁」在第 1 技能槽的输入和目标解析，预期配置为扇形。</para>
    /// <para>流程　按住时提交方向 (3, 4)，0.1 秒后松手。</para>
    /// <para>预期结果　按下时锁定单位方向 (0.6, 0.8)，松手后清除按住序号和技能意图。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void HoldDirectionUntilRelease()
    {
        AbilityScenario.VerifyOperation(1001, AbilitySlot.Skill1, 100101, AbilityInputMode.Hold,
            AbilityTargetType.Direction, AbilityIndicatorType.Sector, AbilityOutOfRangePolicy.Reject);
    }
}
