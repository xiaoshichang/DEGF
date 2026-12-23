namespace Moba.Battle.Tests;

public partial class ReplayTests
{
    private static BattleAssets Assets => ScenarioTests.Assets;

    private static byte[] Record()
    {
        var scenario = new BattleScenario("replay", 3);
        var hero = scenario.Hero("A", 1, 1001, default);
        var ally = scenario.Hero("B", 2, 1002, new(5, 0));
        var enemy = scenario.Hero("C", 7, 1002, new(-6, 0));
        var handle = scenario.Setup(hero, new(BattleChangeKind.Add, modifier: new(BattleAttributeId.MaxHealth, BattleModifierOp.AddBase, 50)));
        scenario.At(.2m).Attack(hero, enemy);
        scenario.At(.2m).Attack(hero, ally).Expect(BattleCommandResult.InvalidTarget);
        scenario.At(.5m).Change(hero, new(BattleChangeKind.Update, modifier: new(BattleAttributeId.MaxHealth, BattleModifierOp.AddBase, 80)), handle);
        scenario.At(1).Change(hero, new(BattleChangeKind.Remove), handle);
        scenario.At(1.2m).Move(hero, 0, 127);
        scenario.At(2.1m).ReleaseStick(hero);
        using var output = new MemoryStream();
        using (var run = scenario.Start(Assets, output)) run.Complete();
        return output.ToArray();
    }

    private static BattleReplayFile Open(byte[] bytes) => new(new MemoryStream(bytes), Assets.Heroes, Assets.Map);
}
