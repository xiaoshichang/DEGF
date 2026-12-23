using Moba.Share.Data;

namespace Moba.Battle.Tests;

public sealed partial class DefinitionTests
{
    /// <summary>
    /// <para>意图　验证技能配置的时间精度、充能和指示器约束。</para>
    /// <para>流程　修改熔炉炮的前摇精度、充能时间、内圈半径和输入方式。</para>
    /// <para>预期结果　多余精度、充能不配套、内外圈相等和输入错配均被拒绝，合法充能组合通过。</para>
    /// </summary>
    [Trait("Milestone", "M6-01")]
    [Fact]
    public void AbilityLoaderChecksSecondsChargesOperationAndIndicatorGeometry()
    {
        var skill = AbilityConfigLoader.Read(AbilityConfigLoader.GetFilePath(100703, Root));
        Assert.Null(AbilityConfigLoader.Validate(skill));
        skill.CastPointSeconds = .00001;
        Assert.NotNull(AbilityConfigLoader.Validate(skill));
        skill.CastPointSeconds = 0;
        skill.MaxCharges = 2;
        Assert.NotNull(AbilityConfigLoader.Validate(skill));
        skill.RechargeSeconds = 1.5;
        Assert.Null(AbilityConfigLoader.Validate(skill));
        skill.Shape.InnerRadius = skill.Shape.Radius;
        Assert.NotNull(AbilityConfigLoader.Validate(skill));
        skill.Shape.InnerRadius = 0;
        skill.InputMode = "SelectPair";
        Assert.NotNull(AbilityConfigLoader.Validate(skill));
    }
}
