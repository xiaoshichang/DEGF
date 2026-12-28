using FixedTick;
using Moba.Share.Data;

namespace Moba.Battle.Simulation;

/// <summary>在输出目录加载正式 JSON 和同一份烘焙地图，独立于工作目录及 DataRuntime。</summary>
public sealed class BattleAssets
{
    public IReadOnlyDictionary<int, HeroDefinition> Heroes { get; }
    public BattleConfig Config { get; }
    public BattleNavigationMap Map { get; }

    public BattleAssets(string? root = null)
    {
        root ??= Path.Combine(AppContext.BaseDirectory, "Data");
        Config = new BattleConfig(root);
        Heroes = Config.Definitions;
        using var stream = File.OpenRead(Path.Combine(root, "Lane.bytes"));
        Map = BattleNavigationMap.Read(stream);
    }
}

/// <summary>只负责一局的固定步长和生命周期。场景与录像分别提供输入，绝不使用墙钟补步。</summary>
public sealed class BattleSimulationRunner : IDisposable
{
    public BattleInstance Battle { get; } = new();
    public ulong CurrentFrameID => Battle.CurrentFrameID;
    public decimal CurrentTime => CurrentFrameID / (decimal)BattleInstance.FrameRate;

    public BattleSimulationRunner(BattleInitData init, BattleNavigationMap map, BattleSystem input)
    {
        Battle.Init(init, map, BattleEntitySimulationMode.Authority, input);
    }

    public static ulong FrameAt(decimal seconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        return checked((ulong)decimal.Ceiling(seconds * BattleInstance.FrameRate));
    }

    public void Step() => Battle.FixedTick(new FixedFrameContext(checked(CurrentFrameID + 1), BattleInstance.FrameRate));

    public void RunUntil(decimal seconds)
    {
        ulong target = FrameAt(seconds);
        if (target < CurrentFrameID)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), "Create a new run to rewind.");
        }
        while (CurrentFrameID < target) Step();
    }

    public void Dispose() => Battle.UnInit();
}
