namespace Moba.Battle.Simulation;

/// <summary>同步专项直接采集联机载荷，独立于只记录输入的战斗录像。</summary>
internal sealed class NetworkFrames
{
    internal BattleFrameSnapshot[] Packets { get; }
    internal BattleFrameState[] States { get; }

    internal NetworkFrames(ScenarioRun run)
    {
        var battle = run.Runner.Battle;
        var encoder = new BattleFrameEncoder(battle);
        var decoder = new BattleFrameStateCodec(battle);
        Packets = new BattleFrameSnapshot[run.EndFrame + 1];
        States = new BattleFrameState[Packets.Length];
        for (int i = 1; i < Packets.Length; ++i)
        {
            run.Step();
            encoder.PrepareFrame();
            var type = i == 1 ? BattleFrameSnapshotType.Full : BattleFrameSnapshotType.Delta;
            Packets[i] = new BattleFrameSnapshot((ulong)i, i * 1000000L / BattleInstance.FrameRate,
                0, BattleFrameSnapshot.NoInputMargin, type, encoder.Encode(type));
            States[i] = new BattleFrameState();
            if (!decoder.TryDecode(Packets[i], States[i - 1], States[i]))
                throw new ScenarioFailure($"Failed to decode snapshot {i}.");
        }
        run.Complete();
    }
}
