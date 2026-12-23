using FixedTick;

namespace Moba.Battle.Tests;

public sealed partial class ChaseSnapshotTests
{
    private static BattleAssets Assets => ScenarioTests.Assets;

    private sealed class LocalInput : BattleSystem
    {
        public override void FixedTick(in FixedFrameContext context)
        {
            if (context.FrameID == 3)
                Battle.GetSystem<BattleIntentSystem>().ProcessCommand(new(1), 2, BattleCommand.MoveDirection(-127, 0));
        }
    }
}
