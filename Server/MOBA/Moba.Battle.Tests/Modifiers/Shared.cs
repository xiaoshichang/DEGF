namespace Moba.Battle.Tests;

public sealed partial class ModifierOwnershipTests
{
    private static ScenarioRun Start()
    {
        var s = new BattleScenario("modifier ownership", .2m);
        s.Hero("A", 1, 1001, default);
        s.Hero("B", 2, 1001, new(3, 0));
        return s.Start(ScenarioTests.Assets);
    }

    private static BattleAttributeComponent Attributes(ScenarioRun run, int index = 0) =>
        ((BattleHero)run.Runner.Battle.GetSystem<BattleEntitySystem>().Entities[index]).Attributes;
}
