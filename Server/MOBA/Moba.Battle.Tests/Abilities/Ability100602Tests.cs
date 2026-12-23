using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "100602")]
public sealed class Ability100602Tests
{
    /// <summary>
    /// <para>意图　验证假面的「替身戏」在第 2 技能槽的输入和目标解析，预期配置为自身圆形。</para>
    /// <para>流程　轻点技能，提交无目标的施法指令。</para>
    /// <para>预期结果　解析为施法者自身，保留施法意图且不显示单位锁定。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void ResolveTapToSelf()
    {
        AbilityScenario.VerifyOperation(1006, AbilitySlot.Skill2, 100602, AbilityInputMode.Tap,
            AbilityTargetType.Self, AbilityIndicatorType.SelfCircle, AbilityOutOfRangePolicy.Reject);
    }
}
