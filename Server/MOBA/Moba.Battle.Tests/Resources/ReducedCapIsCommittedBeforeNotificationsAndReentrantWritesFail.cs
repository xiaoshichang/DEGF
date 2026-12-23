using static Moba.Battle.BattleAttributeId;
using static Moba.Battle.BattleModifierOp;
using static Moba.Battle.BattleResourceChangeReason;

namespace Moba.Battle.Tests;

public sealed partial class ResourceTests
{
    /// <summary>
    /// <para>意图　验证生命上限与当前生命提交后再通知。</para>
    /// <para>流程　增加生命上限并治疗，撤销修正，在上限回调内尝试扣血并追踪通知顺序。</para>
    /// <para>预期结果　回调读取到已裁剪的生命值，重入写入被拒绝，零变化不发通知。</para>
    /// </summary>
    [Trait("Milestone", "M6-02")]
    [Fact]
    public void ReducedCapIsCommittedBeforeNotificationsAndReentrantWritesFail()
    {
        using var run = Start();
        var hero = Hero(run);
        var a = hero.Attributes;
        var r = hero.Resources;
        var changes = new List<string>();
        a.MaxHealth.Changed += (old, current) =>
        {
            changes.Add($"max {old} {current} hp={r.CurrentHealth}");
            Assert.Throws<InvalidOperationException>(() => r.LoseHealth(1));
        };
        a.Health.Changed += (old, current) => changes.Add($"hp {old} {current} max={a.MaxHealth.CurrentValue}");
        r.HealthChanged += (_, _, why) => changes.Add(why.ToString());
        var handle = a.AddModifiers(new BattleAttributeModifier(MaxHealth, AddBase, 500));
        Assert.Equal(1650, r.CurrentHealth);
        Assert.Equal((500, 50), r.Heal(550));
        a.RemoveModifiers(handle);
        Assert.Equal(1650, a.Health.BaseValue);
        Assert.Equal(0, r.LoseHealth(0));
        Assert.Equal((0, 50), r.Heal(50));
        Assert.Equal(new[]
        {
            "max 1650 2150 hp=1650", "hp 1650 2150 max=2150", nameof(Healing),
            "max 2150 1650 hp=1650", "hp 2150 1650 max=1650", nameof(MaxHealthReduced)
        }, changes);
    }
}
