using Moba.Share.Data;

namespace Moba.Battle.Tests;

public sealed partial class DefinitionTests
{
    /// <summary>
    /// <para>意图　验证英雄配置不会自动修复错误。</para>
    /// <para>流程　分别设置重复槽位、重复或缺失技能、法力不足、零法力和过长前摇。</para>
    /// <para>预期结果　非法配置或引用返回错误，重复槽位保留输入值，恢复合法配置后通过。</para>
    /// </summary>
    [Trait("Milestone", "M6-01")]
    [Fact]
    public void HeroLoaderRejectsInvalidSlotsStatsAndReferencesWithoutRepair()
    {
        var hero = HeroConfigLoader.Read(HeroConfigLoader.GetFilePath(1001, Root));
        var skills = AbilityConfigLoader.LoadAll(Root);
        Assert.Null(HeroConfigLoader.Validate(hero));
        hero.Abilities[1].Slot = "Skill1";
        Assert.NotNull(HeroConfigLoader.Validate(hero));
        Assert.Equal("Skill1", hero.Abilities[1].Slot);
        hero.Abilities[1].Slot = "Skill2";
        hero.Abilities[1].AbilityId = 100101;
        Assert.NotNull(HeroConfigLoader.Validate(hero));
        hero.Abilities[1].AbilityId = 999999;
        Assert.Contains("999999", hero.ValidateAbilityReferences(skills));
        hero.Abilities[1].AbilityId = 100102;
        hero.Attributes.MaxMana = 1;
        Assert.NotNull(hero.ValidateAbilityReferences(skills));
        hero.Attributes.MaxMana = 0;
        Assert.NotNull(HeroConfigLoader.Validate(hero));
        hero.Attributes.MaxMana = 400;
        Assert.Null(HeroConfigLoader.Validate(hero));
        hero.Attributes.AttackWindupSeconds = hero.Attributes.AttackIntervalSeconds + .01;
        Assert.NotNull(HeroConfigLoader.Validate(hero));
    }
}
