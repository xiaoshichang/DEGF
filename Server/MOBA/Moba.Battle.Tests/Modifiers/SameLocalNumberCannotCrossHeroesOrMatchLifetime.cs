using static Moba.Battle.BattleAttributeId;
using static Moba.Battle.BattleModifierOp;

namespace Moba.Battle.Tests;

public sealed partial class ModifierOwnershipTests
{
    /// <summary>
    /// <para>意图　验证相同编号的修正句柄按英雄和对局隔离。</para>
    /// <para>流程　在两局和多个英雄上分别添加修正，交叉使用句柄，再销毁旧局并尝试复用。</para>
    /// <para>预期结果　不同来源的同号句柄不可互换，旧局句柄失效，新局修正保持有效。</para>
    /// </summary>
    [Trait("Milestone", "M6-03")]
    [Fact]
    public void SameLocalNumberCannotCrossHeroesOrMatchLifetime()
    {
        using var next = Start();
        var fresh = Attributes(next);
        var bonus = new BattleAttributeModifier(AttackDamage, AddBase, 25);
        var current = fresh.AddModifiers(bonus);
        BattleAttributeComponent old;
        BattleModifierHandle stale;
        using (var run = Start())
        {
            old = Attributes(run);
            var other = Attributes(run, 1);
            stale = old.AddModifiers(bonus);
            var peer = other.AddModifiers(bonus);
            Assert.Equal(stale.Value, peer.Value);
            Assert.NotEqual(stale, peer);
            Assert.Throws<ArgumentException>(() => other.RemoveModifiers(stale));
            Assert.Throws<ArgumentException>(() => old.UpdateModifiers(peer, bonus));
            Assert.True(other.HasModifiers(peer));
            Assert.Equal(95, other.AttackDamage.CurrentValue);
        }
        Assert.False(old.HasModifiers(stale));
        Assert.Throws<InvalidOperationException>(() => old.AddModifiers(bonus));
        Assert.Equal(current.Value, stale.Value);
        Assert.False(fresh.HasModifiers(stale));
        Assert.Throws<ArgumentException>(() => fresh.RemoveModifiers(stale));
        Assert.True(fresh.HasModifiers(current));
    }
}
