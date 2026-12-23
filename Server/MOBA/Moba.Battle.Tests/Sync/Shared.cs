using FixedTick;

namespace Moba.Battle.Tests;

public sealed partial class SyncTests
{
    private static BattleAssets Assets => ScenarioTests.Assets;

    private static BattleInput Move(uint seq, ulong target, sbyte x, sbyte y)
    {
        if (!BattleCommandCodec.TryEncode(seq, target, BattleCommand.MoveDirection(x, y), out _, out var input))
            throw new InvalidOperationException();
        return input;
    }

    private sealed class ServerInput(PlayerInputQueue queue) : BattleSystem
    {
        public override void FixedTick(in FixedFrameContext context) => queue.Process(context, Battle.GetSystem<BattleIntentSystem>());
    }
}
