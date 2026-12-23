using FixedTick;

namespace Moba.Battle.Tests;

public sealed partial class ResourceTests
{
    private sealed class ObserveInput : BattleSystem
    {
        public int ManaAtInput { get; private set; }
        public FixedVector2 PositionAtInput { get; private set; }

        public override void FixedTick(in FixedFrameContext context)
        {
            if (context.FrameID != BattleInstance.FrameRate) return;
            var hero = (BattleHero)Battle.GetSystem<BattleEntitySystem>().Entities[0];
            ManaAtInput = hero.Resources.CurrentMana;
            PositionAtInput = hero.Transform.Position;
            hero.Resources.TrySpendMana(8);
            Battle.GetSystem<BattleIntentSystem>().ProcessCommand(hero.Id, 1, BattleCommand.MoveDirection(127, 0));
        }
    }

    /// <summary>
    /// <para>意图　验证整秒回蓝、输入和移动的执行顺序。</para>
    /// <para>流程　清空法力，在第 1 秒的输入阶段记录位置和法力，消耗 8 点并提交移动。</para>
    /// <para>预期结果　输入时已恢复 8 点且尚未移动，步末法力为零，位移只积分一次。</para>
    /// </summary>
    [Trait("Milestone", "M6-02")]
    [Fact]
    [Trait("Milestone", "M6-03")]
    public void WholeSecondRegenerationPrecedesInputAndMovementHappensOnceAfterIt()
    {
        using var setup = Start();
        var input = new ObserveInput();
        using var run = new BattleSimulationRunner(setup.Init, ScenarioTests.Assets.Map, input);
        var hero = (BattleHero)run.Battle.GetSystem<BattleEntitySystem>().Entities[0];
        Assert.True(hero.Resources.TrySpendMana(400));
        run.RunUntil(1);
        Assert.Equal(8, input.ManaAtInput);
        Assert.Equal(0, hero.Resources.CurrentMana);
        Assert.Equal(FixedVector2.Zero, input.PositionAtInput);
        Assert.Equal(new FixedVector2(FixedPoint.FromRatio(65, 300), 0), hero.Transform.Position);
    }
}
