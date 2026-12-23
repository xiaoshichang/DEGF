using static Moba.Battle.BattleAttributeId;
using static Moba.Battle.BattleModifierOp;

namespace Moba.Battle.Tests;

public sealed partial class ModifierOwnershipTests
{
    /// <summary>
    /// <para>意图　保证失败的属性修改不会部分提交。</para>
    /// <para>流程　提交负生命上限、超限韧性、重复项和空组，再添加零值修正。</para>
    /// <para>预期结果　原值和句柄不变，失败不触发通知也不消耗编号，零值修正持有有效句柄。</para>
    /// </summary>
    [Trait("Milestone", "M6-03")]
    [Fact]
    public void FailedTransactionsDoNotCommitPartialValuesEventsOrNumbers()
    {
        using var run = Start();
        var a = Attributes(run);
        var handle = a.AddModifiers(new(Armor, AddBase, 10), new(Tenacity, AddBase, (FixedPoint).7m));
        var events = new List<int>();
        a.Armor.Changed += (_, value) => events.Add(value);
        Assert.Throws<ArgumentException>(() => a.UpdateModifiers(handle, new(Armor, AddBase, 50), new(MaxHealth, AddBase, -1650)));
        Assert.Throws<ArgumentException>(() => a.AddModifiers(new(Armor, AddBase, 20), new(Tenacity, AddBase, (FixedPoint).4m)));
        Assert.Throws<ArgumentException>(() => a.AddModifiers(new(Armor, AddBase, 1), new(Armor, AddBase, 2)));
        Assert.Throws<ArgumentException>(() => a.AddModifiers());
        Assert.Empty(events);
        Assert.True(a.HasModifiers(handle));
        Assert.Equal(70, a.Armor.CurrentValue);
        Assert.Equal((FixedPoint).7m, a.Tenacity.CurrentValue);
        var next = a.AddModifiers(new BattleAttributeModifier(Armor, AddBase, 0));
        Assert.Equal(handle.Value + 1, next.Value);
        Assert.True(a.HasModifiers(next));
        Assert.Empty(events);
        a.RemoveModifiers(handle);
        Assert.Equal(60, Assert.Single(events));
    }
}
