using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "100703")]
public sealed class Ability100703Tests
{
    /// <summary>
    /// <para>意图　验证铆钉的「熔炉炮」在第 3 技能槽的输入和目标解析，预期配置为地面圆形。</para>
    /// <para>流程　先空目标开始蓄力，0.1 秒后松手提交落点 (2, 1)。</para>
    /// <para>预期结果　蓄力时目标为空，松手后保留指定落点和释放意图，按住序号清零。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void ResolvePointOnChargeRelease()
    {
        AbilityScenario.VerifyOperation(1007, AbilitySlot.Skill3, 100703, AbilityInputMode.Charge,
            AbilityTargetType.Point, AbilityIndicatorType.GroundCircle, AbilityOutOfRangePolicy.ClampToRange);
    }
}
