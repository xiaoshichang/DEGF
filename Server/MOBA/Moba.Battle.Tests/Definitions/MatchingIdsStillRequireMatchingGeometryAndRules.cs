using Moba.Share.Data;

namespace Moba.Battle.Tests;

public sealed partial class DefinitionTests
{
    /// <summary>
    /// <para>意图　验证开局校验能识别相同 ID 下的定义差异。</para>
    /// <para>流程　保持开局消息不变，依次换用不同扇形角度、不同追击间隔和缺少英雄的本地定义。</para>
    /// <para>预期结果　三次解码均失败。</para>
    /// </summary>
    [Trait("Milestone", "M6-01")]
    [Fact]
    public void MatchingIdsStillRequireMatchingGeometryAndRules()
    {
        using var run = new BattleScenario("compatibility", 1).Start(ScenarioTests.Assets);
        var init = run.Init;
        var bytes = BattleInitDataCodec.Encode(init);
        var local = new Dictionary<int, HeroDefinition>(ScenarioTests.Assets.Heroes);
        var h = local[1001];
        var a = h.Skill1;
        var altered = new Ability(a.Id, a.TargetType, a.OutOfRangePolicy, a.InputTrigger, a.CastRange, a.ManaCost, a.CooldownSeconds,
            a.CastPointSeconds, a.RecoverySeconds, a.MaxCharges, a.RechargeSeconds, new AbilityShape(0, 0, 0, 90, 0));
        local[h.Id] = new HeroDefinition(h.Id, h.Attributes, BasicAttackType.Melee, altered, h.Skill2, h.Skill3, h.ConflictRules);
        Assert.False(BattleInitDataCodec.TryDecode(init.BattleId, bytes, local, out _));
        var rules = BattleRulesConfigLoader.Load(Root);
        rules.ChaseRepathInterval += .1;
        var different = rules.Compile(AbilityConfigLoader.LoadAll(Root).Values);
        local[h.Id] = new HeroDefinition(h.Id, h.Attributes, BasicAttackType.Melee, a, h.Skill2, h.Skill3, different);
        Assert.False(BattleInitDataCodec.TryDecode(init.BattleId, bytes, local, out _));
        local.Remove(h.Id);
        Assert.False(BattleInitDataCodec.TryDecode(init.BattleId, bytes, local, out _));
    }
}
