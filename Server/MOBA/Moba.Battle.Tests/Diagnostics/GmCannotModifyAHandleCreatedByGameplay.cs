#if DEBUG
namespace Moba.Battle.Tests;

public sealed partial class DiagnosticsTests
{
    /// <summary>
    /// <para>意图　限制 GM 对玩法修正的修改权限。</para>
    /// <para>流程　通过属性组件增加护甲，再用 GM 按相同编号尝试更新和删除。</para>
    /// <para>预期结果　两次操作均被拒绝，护甲仍为 65，列表标记来源为 Gameplay。</para>
    /// </summary>
    [Fact]
    [Trait("Milestone", "M6-03")]
    public void GmCannotModifyAHandleCreatedByGameplay()
    {
        using var run = new BattleScenario("GM ownership", 1).Start(ScenarioTests.Assets);
        var hero = (BattleHero)run.Runner.Battle.GetSystem<BattleEntitySystem>().Entities[0];
        var handle = hero.Attributes.AddModifiers(new BattleAttributeModifier(BattleAttributeId.Armor, BattleModifierOp.AddBase, 5));
        var gm = new BattleAttributeCommands();
        string Execute(string command) => gm.Execute(hero, command, 0, handle.Value.ToString(), "Armor", "AddBase", "15", null);
        Assert.Throws<ArgumentException>(() => Execute("remove"));
        Assert.Throws<ArgumentException>(() => Execute("update"));
        Assert.True(hero.Attributes.HasModifiers(handle));
        Assert.Equal(65, hero.Attributes.Armor.CurrentValue);
        Assert.Contains("Gameplay", Execute("list"));
    }
}
#endif
