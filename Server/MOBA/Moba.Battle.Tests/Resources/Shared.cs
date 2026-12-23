namespace Moba.Battle.Tests;

public sealed partial class ResourceTests
{
    private static ScenarioRun Start()
    {
        var s = new BattleScenario("resources", 2);
        s.Hero("A", 1, 1001, default);
        s.Hero("B", 2, 1001, new(-4, 0));
        return s.Start(ScenarioTests.Assets);
    }

    private static BattleHero Hero(ScenarioRun run, int index = 0) =>
        (BattleHero)run.Runner.Battle.GetSystem<BattleEntitySystem>().Entities[index];
}
