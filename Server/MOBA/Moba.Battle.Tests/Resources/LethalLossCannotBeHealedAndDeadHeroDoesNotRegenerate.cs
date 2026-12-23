using static Moba.Battle.BattleResourceChangeReason;

namespace Moba.Battle.Tests;

public sealed partial class ResourceTests
{
    /// <summary>
    /// <para>意图　验证死亡后的资源规则。</para>
    /// <para>流程　耗尽法力后造成致死伤害，继续扣血、治疗并推进 2 秒。</para>
    /// <para>预期结果　只产生一次实际扣血通知，死亡后生命和法力均保持为零。</para>
    /// </summary>
    [Trait("Milestone", "M6-02")]
    [Fact]
    public void LethalLossCannotBeHealedAndDeadHeroDoesNotRegenerate()
    {
        using var run = Start();
        var r = Hero(run).Resources;
        var changes = new List<(int, int, BattleResourceChangeReason)>();
        r.HealthChanged += (old, current, why) => changes.Add((old, current, why));
        Assert.True(r.TrySpendMana(400));
        Assert.Equal(1650, r.LoseHealth(9999));
        Assert.Equal(0, r.LoseHealth(10));
        Assert.Equal((0, 0), r.Heal(15));
        run.Complete();
        Assert.Equal((1650, 0, HealthLost), Assert.Single(changes));
        Assert.Equal(0, r.CurrentMana);
        Assert.Equal(0, r.CurrentHealth);
    }
}
