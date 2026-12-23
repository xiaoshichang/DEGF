using static Moba.Battle.BattleAttributeId;
using static Moba.Battle.BattleModifierOp;

namespace Moba.Battle.Tests;

public sealed partial class ResourceTests
{
    /// <summary>
    /// <para>意图　验证减速和重伤分别取最强效果。</para>
    /// <para>流程　叠加加速与两档减速、重伤，治疗后撤销较强的一组，再次治疗。</para>
    /// <para>预期结果　移速从 3.9 恢复至 6.24，同量治疗从 40 提升至 75，超出上限的部分计入溢出。</para>
    /// </summary>
    [Trait("Milestone", "M6-02")]
    [Fact]
    public void OnlyStrongestSlowAndHealingReductionApplyUntilRemoved()
    {
        using var run = Start();
        var hero = Hero(run);
        var a = hero.Attributes;
        var r = hero.Resources;
        r.LoseHealth(200);
        a.AddModifiers(new(MoveSpeed, MultiplyAdditive, (FixedPoint).2m), new(MoveSpeed, MultiplyCompound, (FixedPoint).8m),
            new(HealingReceivedMultiplier, MultiplyCompound, (FixedPoint).75m));
        var strong = a.AddModifiers(new(MoveSpeed, MultiplyCompound, (FixedPoint).5m),
            new(HealingReceivedMultiplier, MultiplyCompound, (FixedPoint).4m));
        Assert.Equal((FixedPoint)3.9m, hero.Movement.State.Speed);
        Assert.Equal((40, 0), r.Heal(100));
        a.RemoveModifiers(strong);
        Assert.Equal((FixedPoint)6.24m, hero.Movement.State.Speed);
        Assert.Equal((75, 0), r.Heal(100));
        Assert.Equal((85, 65), r.Heal(200));
    }
}
