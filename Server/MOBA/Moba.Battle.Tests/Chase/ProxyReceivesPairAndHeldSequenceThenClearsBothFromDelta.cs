using static Moba.Battle.AbilitySlot;

namespace Moba.Battle.Tests;

public sealed partial class ChaseSnapshotTests
{
    /// <summary>
    /// <para>意图　验证代理能从增量快照还原并清除双目标和按住序号。</para>
    /// <para>流程　一人反序选择两个敌人，另一人在移动中举盾，随后起步打断双选并取消举盾。</para>
    /// <para>预期结果　代理先还原目标顺序、技能槽和开始序号，再清除锁定与按住状态，保留手动移动。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void ProxyReceivesPairAndHeldSequenceThenClearsBothFromDelta()
    {
        var s = new BattleScenario("lock snapshot", .2m);
        var a = s.Hero("pair", 1, 1009, default);
        var b = s.Hero("shield", 2, 1001, new(-2, 0));
        s.Hero("first", 6, 1002, new(2, 0));
        s.Hero("second", 7, 1002, new(4, 0));
        var pair = BattleTarget.FromEntityPair(new(7), new(6));
        s.At(.1m).Send(a, BattleCommand.CastAbility(Skill3, pair));
        s.At(0).Move(b, -127, 0);
        var hold = s.At(.1m).Begin(b, Skill1, BattleTarget.FromDirection(FixedVector2.UnitX));
        s.At(.2m).Move(a, 127, 0);
        s.At(.2m).Cancel(hold);
        using var bytes = new MemoryStream();
        using (var run = s.Start(Assets, bytes)) run.Complete();
        using var file = new BattleReplayFile(new MemoryStream(bytes.ToArray()), Assets.Heroes, Assets.Map);
        var client = new BattleInstance();
        client.Init(file.Init, Assets.Map, BattleEntitySimulationMode.Proxy, new LocalInput());
        try
        {
            var entities = client.GetSystem<BattleEntitySystem>().Entities;
            var caster = (BattleHero)entities[0];
            var shield = (BattleHero)entities[1];
            client.ApplyProxyState(file.Seek(3));
            Assert.Equal(Skill3, caster.Intent.LockedSlot);
            Assert.Equal(pair, caster.Intent.LockedTarget);
            Assert.Null(caster.Intent.AbilityIntent);
            Assert.Equal(2u, shield.Intent.HeldCommandSeq);
            Assert.Equal(BattleTarget.None, shield.Intent.LockedTarget);
            Assert.Equal(BattleMovementControl.Manual, shield.Movement.Control);
            client.ApplyProxyState(file.Seek(6));
            Assert.Equal(BattleTarget.None, caster.Intent.LockedTarget);
            Assert.Equal(0u, shield.Intent.HeldCommandSeq);
            Assert.Equal(BattleMovementControl.Manual, caster.Movement.Control);
        }
        finally
        {
            client.UnInit();
        }
    }
}
