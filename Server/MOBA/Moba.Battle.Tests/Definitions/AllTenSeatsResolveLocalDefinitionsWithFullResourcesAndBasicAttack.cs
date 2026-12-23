using Moba.Share.Data;

namespace Moba.Battle.Tests;

public sealed partial class DefinitionTests
{
    /// <summary>
    /// <para>意图　核对十个席位的英雄、基础属性和技能装配。</para>
    /// <para>流程　编码完整开局，使用独立加载的本地定义解码，再逐席检查出生信息和四个槽位。</para>
    /// <para>预期结果　实体与姿态一致，十名英雄满血满蓝，近远程普攻和 30 个技能均绑定到预期槽位。</para>
    /// </summary>
    [Trait("Milestone", "M6-01")]
    [Fact]
    public void AllTenSeatsResolveLocalDefinitionsWithFullResourcesAndBasicAttack()
    {
        using var run = new BattleScenario("lineup", 1).Start(ScenarioTests.Assets);
        var client = new BattleConfig(Root);
        var init = run.Init;
        var payload = BattleInitDataCodec.Encode(init);
        Assert.Equal(BattleInitDataCodec.MessageBytes, payload.Length);
        Assert.True(BattleInitDataCodec.TryDecode(init.BattleId, payload, client.Definitions, out var decoded));
        Assert.Equal(init.RandomSeed, decoded.RandomSeed);
        Assert.Equal(10, client.Heroes.Count);
        Assert.Equal(30, client.Abilities.Count);
        var skillIds = new HashSet<int>();
        for (int i = 0; i < 10; ++i)
        {
            var seat = decoded.Heroes[i];
            int id = 1001 + i;
            Assert.Equal(id, seat.Seat.HeroId);
            Assert.Equal(i < 5 ? 1 : 2, seat.Seat.TeamId);
            Assert.Same(client.Definitions[id], seat.Definition);
            Assert.NotSame(init.Heroes[i].Definition, seat.Definition);
            Assert.Equal(init.Heroes[i].EntityId, seat.EntityId);
            Assert.Equal(init.Heroes[i].SpawnPosition, seat.SpawnPosition);
            Assert.Equal(init.Heroes[i].SpawnDirection, seat.SpawnDirection);
            var hero = (BattleHero)run.Runner.Battle.GetSystem<BattleEntitySystem>().GetEntity(seat.EntityId);
            var basis = client.Heroes[id].Attributes;
            var state = hero.CaptureState().Attributes;
            Assert.Equal(basis.MaxHealth, state.Health);
            Assert.Equal(basis.MaxMana, state.Mana);
            Assert.True(state.Mana > 0);
            Assert.Equal(basis.AttackDamage, state.AttackDamage);
            Assert.Equal(basis.AbilityPower, state.AbilityPower);
            Assert.Equal(basis.Armor, state.Armor);
            Assert.Equal(basis.MagicResist, state.MagicResist);
            Assert.Equal((FixedPoint)basis.CollisionRadius, state.CollisionRadius);
            Assert.Equal((FixedPoint)basis.MoveSpeed, state.MoveSpeed);

            var attack = hero.Abilities[AbilitySlot.BasicAttack];
            var expected = id is 1001 or 1005 or 1006 or 1010 ? Ability.MeleeBasicAttack : Ability.RangedBasicAttack;
            Assert.Same(expected, attack.Ability);
            Assert.Equal(AbilityActivationPolicy.Repeat, attack.Ability.ActivationPolicy);
            Assert.Equal(AbilityOutOfRangePolicy.Chase, attack.Ability.OutOfRangePolicy);
            Assert.Equal((FixedPoint)basis.AttackRange, attack.CastRange);
            // JSON 中有循环小数，英雄属性按万分之一秒四舍五入。
            Assert.Equal((FixedPoint)Math.Round((decimal)basis.AttackWindupSeconds, 4, MidpointRounding.AwayFromZero), attack.CastPointSeconds);
            Assert.Equal((FixedPoint)Math.Round((decimal)basis.AttackIntervalSeconds, 4, MidpointRounding.AwayFromZero), attack.AttackIntervalSeconds);
            foreach (var binding in client.Heroes[id].Abilities)
            {
                var slot = Enum.Parse<AbilitySlot>(binding.Slot);
                Assert.Equal(binding.AbilityId, hero.Abilities[slot].AbilityId);
                Assert.True(skillIds.Add(binding.AbilityId));
            }
        }
        Assert.Equal(client.Abilities.Keys.Order(), skillIds.Order());
    }
}
