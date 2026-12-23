using static Moba.Battle.BattleResourceChangeReason;

namespace Moba.Battle.Tests;

public sealed partial class ResourceTests
{
    /// <summary>
    /// <para>意图　核对法力不足、封顶和无效资源请求。</para>
    /// <para>流程　依次超额消耗、零消耗、正常消耗、主动恢复和整秒回蓝，再传入负数。</para>
    /// <para>预期结果　只对实际变化发出三次通知，法力封顶在 400，负数请求报错。</para>
    /// </summary>
    [Trait("Milestone", "M6-02")]
    [Fact]
    public void InsufficientManaAndCappedRestoresPublishOnlyAppliedChanges()
    {
        using var run = Start();
        var r = Hero(run).Resources;
        var changes = new List<(int, int, BattleResourceChangeReason)>();
        r.ManaChanged += (old, current, why) => changes.Add((old, current, why));
        Assert.False(r.TrySpendMana(401));
        Assert.True(r.TrySpendMana(0));
        Assert.True(r.TrySpendMana(11));
        Assert.Equal(7, r.RestoreMana(7));
        Assert.Equal(4, r.MissingMana);
        run.Complete();
        Assert.Equal(0, r.RestoreMana(1));
        Assert.Equal(new[] { (400, 389, ManaSpent), (389, 396, ManaRestored), (396, 400, ManaRestored) }, changes);
        Assert.Equal(400, Hero(run).Attributes.Mana.BaseValue);
        Assert.Throws<ArgumentOutOfRangeException>(() => r.TrySpendMana(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.RestoreMana(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.Heal(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.LoseHealth(-1));
    }
}
