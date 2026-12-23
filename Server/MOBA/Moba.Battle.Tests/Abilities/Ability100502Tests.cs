using Moba.Share.Data;

namespace Moba.Battle.Tests;

[Trait("AbilityId", "100502")]
public sealed class Ability100502Tests
{
    /// <summary>
    /// <para>意图　验证断契的「血契」在第 2 技能槽的输入和目标解析，预期配置为无范围指示器。</para>
    /// <para>流程　提交一次无目标的开关指令，监听独立技能请求。</para>
    /// <para>预期结果　目标为自身，只交付一次独立请求且不占用待施法槽。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-01")]
    [Trait("Milestone", "M6-04")]
    public void DispatchIndependentToggle()
    {
        AbilityScenario.VerifyOperation(1005, AbilitySlot.Skill2, 100502, AbilityInputMode.Toggle,
            AbilityTargetType.Self, AbilityIndicatorType.None, AbilityOutOfRangePolicy.Reject);
    }
}
