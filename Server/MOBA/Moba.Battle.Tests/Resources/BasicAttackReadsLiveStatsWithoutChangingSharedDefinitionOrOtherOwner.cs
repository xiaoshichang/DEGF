using static Moba.Battle.BattleAttributeId;
using static Moba.Battle.BattleModifierOp;

namespace Moba.Battle.Tests;

public sealed partial class ResourceTests
{
    /// <summary>
    /// <para>意图　验证普攻槽读取所属英雄的实时属性。</para>
    /// <para>流程　两名英雄共享定义，仅修改一人的攻速和射程，读取两人的普攻数据后撤销。</para>
    /// <para>预期结果　仅本人间隔缩短至 0.55 秒、射程增至 3.9 米，前摇不变，撤销后两人一致。</para>
    /// </summary>
    [Trait("Milestone", "M6-02")]
    [Fact]
    public void BasicAttackReadsLiveStatsWithoutChangingSharedDefinitionOrOtherOwner()
    {
        using var run = Start();
        var a = Hero(run);
        var b = Hero(run, 1);
        var attack = a.Abilities[AbilitySlot.BasicAttack];
        var peer = b.Abilities[AbilitySlot.BasicAttack];
        Assert.NotSame(attack, peer);
        Assert.Same(attack.Ability, peer.Ability);
        var source = a.Attributes.AddModifiers(new(AttackSpeedBonus, AddBase, 1), new(AttackRange, AddBase, 2));
        Assert.Equal((FixedPoint).55m, attack.AttackIntervalSeconds);
        Assert.Equal((FixedPoint).3m, attack.CastPointSeconds);
        Assert.Equal((FixedPoint)3.9m, attack.CastRange);
        Assert.Equal((FixedPoint)1.1m, peer.AttackIntervalSeconds);
        Assert.Equal((FixedPoint)1.9m, peer.CastRange);
        a.Attributes.RemoveModifiers(source);
        Assert.Equal(peer.AttackIntervalSeconds, attack.AttackIntervalSeconds);
        Assert.Equal(peer.CastRange, attack.CastRange);
    }
}
