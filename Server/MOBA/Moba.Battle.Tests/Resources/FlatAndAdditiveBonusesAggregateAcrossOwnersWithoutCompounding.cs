using static Moba.Battle.BattleAttributeId;
using static Moba.Battle.BattleModifierOp;

namespace Moba.Battle.Tests;

public sealed partial class ResourceTests
{
    /// <summary>
    /// <para>意图　验证多来源固定值与百分比按组叠加。</para>
    /// <para>流程　对 1650 点基础生命添加两项固定值和两项比例加成，再撤销其中一组。</para>
    /// <para>预期结果　最大生命先为 2600，撤销后为 1925，基础值始终不变。</para>
    /// </summary>
    [Trait("Milestone", "M6-02")]
    [Fact]
    public void FlatAndAdditiveBonusesAggregateAcrossOwnersWithoutCompounding()
    {
        using var run = Start();
        var a = Hero(run).Attributes;
        a.AddModifiers(new BattleAttributeModifier(MaxHealth, MultiplyAdditive, (FixedPoint).1m));
        var first = a.AddModifiers(new(MaxHealth, AddBase, 250), new(MaxHealth, MultiplyAdditive, (FixedPoint).2m));
        a.AddModifiers(new BattleAttributeModifier(MaxHealth, AddBase, 100));
        Assert.Equal(2600, a.MaxHealth.CurrentValue);
        Assert.Equal(1650, a.MaxHealth.BaseValue);
        a.RemoveModifiers(first);
        Assert.Equal(1925, a.MaxHealth.CurrentValue);
    }
}
