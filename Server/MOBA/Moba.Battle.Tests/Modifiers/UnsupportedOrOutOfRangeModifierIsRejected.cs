using static Moba.Battle.BattleAttributeId;
using static Moba.Battle.BattleModifierOp;

namespace Moba.Battle.Tests;

public sealed partial class ModifierOwnershipTests
{
    /// <summary>
    /// <para>意图　验证属性修正的操作限制和数值边界。</para>
    /// <para>流程　按参数表向即时资源、固定属性和动态属性提交不支持或越界的修正。</para>
    /// <para>预期结果　每组输入都抛出参数异常且不留下生效中的修正。</para>
    /// </summary>
    [Trait("Milestone", "M6-03")]
    [Theory]
    [InlineData(Health, AddBase, 1)]
    [InlineData(Mana, AddBase, 1)]
    [InlineData(MaxMana, AddBase, 1)]
    [InlineData(AbilityPower, AddBase, 1)]
    [InlineData(AttackIntervalSeconds, AddBase, 1)]
    [InlineData(AttackWindupSeconds, AddBase, 1)]
    [InlineData(CollisionRadius, AddBase, 1)]
    [InlineData(AttackSpeedBonus, AddBase, -1)]
    [InlineData(AttackRange, AddBase, -2)]
    [InlineData(AttackDamage, AddBase, -71)]
    [InlineData(MaxHealth, MultiplyAdditive, -1)]
    [InlineData(MoveSpeed, MultiplyAdditive, -1)]
    [InlineData(HealingReceivedMultiplier, MultiplyCompound, 2)]
    public void UnsupportedOrOutOfRangeModifierIsRejected(BattleAttributeId attribute, BattleModifierOp op, int magnitude)
    {
        using var run = Start();
        var a = Attributes(run);
        Assert.Throws<ArgumentException>(() => a.AddModifiers(new BattleAttributeModifier(attribute, op, magnitude)));
        Assert.Empty(a.EnumerateModifiers());
    }
}
