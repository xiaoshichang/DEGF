using static Moba.Battle.BattleAttributeId;
using static Moba.Battle.BattleModifierOp;

namespace Moba.Battle.Tests;

public sealed partial class ModifierOwnershipTests
{
    /// <summary>
    /// <para>意图　验证整组替换和重叠来源的撤销。</para>
    /// <para>流程　降低双抗，修改传入数组并叠加另一来源的护甲，再将首组替换为攻击加成后逐组移除。</para>
    /// <para>预期结果　双抗最低为零，替换恢复旧属性且保留其他来源，重复撤销报错。</para>
    /// </summary>
    [Trait("Milestone", "M6-03")]
    [Fact]
    public void ReplacingGroupRestoresOmittedAttributesAndPreservesOverlappingSource()
    {
        using var run = Start();
        var a = Attributes(run);
        var modifiers = new BattleAttributeModifier[] { new(Armor, AddBase, -90), new(MagicResist, AddBase, -60) };
        var group = a.AddModifiers(modifiers);
        modifiers[0] = new(Armor, AddBase, 999);
        var extra = a.AddModifiers(new BattleAttributeModifier(Armor, AddBase, 20));
        Assert.Equal(0, a.Armor.CurrentValue);
        Assert.Equal(0, a.MagicResist.CurrentValue);
        a.UpdateModifiers(group, new BattleAttributeModifier(AttackDamage, AddBase, 12));
        Assert.True(a.HasModifiers(group));
        Assert.Equal(80, a.Armor.CurrentValue);
        Assert.Equal(45, a.MagicResist.CurrentValue);
        Assert.Equal(82, a.AttackDamage.CurrentValue);
        a.RemoveModifiers(group);
        Assert.Equal(70, a.AttackDamage.CurrentValue);
        Assert.True(a.HasModifiers(extra));
        Assert.Throws<ArgumentException>(() => a.RemoveModifiers(group));
        a.RemoveModifiers(extra);
        Assert.Equal(60, a.Armor.CurrentValue);
    }
}
