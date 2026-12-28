namespace Moba.Battle.Simulation;

/// <summary>命令行播放与 Unity 一样直接索引预计算结果。</summary>
public sealed class BattleReplayRunner(BattleReplayFile file)
{
    public int Current { get; private set; }
    public ReplayFrame Frame => file.Read(Current);

    public void Seek(decimal seconds)
    {
        int step = checked((int)BattleSimulationRunner.FrameAt(seconds));
        if (step > file.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds));
        }
        Current = step;
    }

    public void End() => Current = file.Count;

    public void Step()
    {
        if (Current == file.Count)
        {
            throw new InvalidOperationException("Replay complete.");
        }
        Current++;
    }
}

public sealed record StateDifference(string Field, ulong? Expected, ulong? Actual)
{
    public static StateDifference? First(IReadOnlyDictionary<string, ulong> expected, IReadOnlyDictionary<string, ulong> actual)
    {
        foreach (var (key, value) in expected)
        {
            if (!actual.TryGetValue(key, out var other))
            {
                return new(key, value, null);
            }
            if (value != other)
            {
                return new(key, value, other);
            }
        }
        foreach (var (key, value) in actual)
        {
            if (!expected.ContainsKey(key))
            {
                return new(key, null, value);
            }
        }
        return null;
    }
}
