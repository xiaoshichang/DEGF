using FixedTick;
using DE.Server.NativeBridge;
using Moba.Battle;
using Moba.Timing;

namespace Moba;

/// <summary>单局服务端驱动，在房间所在的 Game 线程上运行权威模拟。</summary>
public sealed class ServerBattle
{
    private static readonly BattleNavigationMap Lane = LoadLane();
    private FixedTickScheduler? _scheduler;
    internal BattleRecorder? Recorder { get; private set; }
    private Action<FixedFrameContext>? _onFixedTick;

    private static BattleNavigationMap LoadLane()
    {
        using var stream = typeof(ServerBattle).Assembly.GetManifestResourceStream("Moba.Lane.bytes")
            ?? throw new InvalidDataException("Missing baked lane map.");
        return BattleNavigationMap.Read(stream);
    }

    internal ServerBattle()
    {
        Players = new ServerBattlePlayers(this);
    }

    public Guid BattleId { get; private set; }
    public BattleInstance Battle { get; } = new BattleInstance();
    public ServerBattlePlayers Players { get; }
    public ServerBattleInput Input { get; } = new();
#if DEBUG
    internal BattleAttributeCommands AttributeCommands { get; } = new();
#endif
    public ServerBattleFrameStateSync FrameStateSync { get; } = new();
    internal byte[] InitPayload { get; private set; } = Array.Empty<byte>();
    internal BattleEntityIdAllocator EntityIds => Battle.GetSystem<BattleEntitySystem>().Ids;
    public ulong CurrentFrameID => Battle.CurrentFrameID;
    public long PendingFrames => _scheduler?.PendingFrames ?? 0;

    /// <summary>先初始化共享模拟，再启动本局定时调度。启动失败时撤销已完成的初始化。</summary>
    internal void Init(ServerMOBASpace room, BattleInitData initData,
        Action<FixedFrameContext>? onFixedTick, Action onFailure)
    {
        InitPayload = BattleInitDataCodec.Encode(initData, Lane);
        BattleId = initData.BattleId;
        try
        {
            Battle.Init(initData, Lane, BattleEntitySimulationMode.Authority, Input);
            Players.Init(room, initData.Heroes);
            _onFixedTick = onFixedTick;
            FrameStateSync.Init(room, Battle);
            StartRecording();
            _scheduler = new FixedTickScheduler(room.Guid, BattleInstance.FrameRate, OnFixedTick, onFailure);
            _scheduler.Start(initData.BattleStartTimeUs);
        }
        catch
        {
            UnInit();
            throw;
        }
    }

    /// <summary>所有局内实体共用本局编号，包括没有主控玩家的单位。</summary>
    public BattleEntityId AllocateEntityId()
    {
        if (!Battle.IsInitialized)
        {
            throw new InvalidOperationException("Only an active battle can allocate entity IDs.");
        }
        return EntityIds.Allocate();
    }

    internal bool IsMember(ServerMOBAAvatar avatar)
    {
        return avatar is { IsInitialized: true } && avatar.SpaceCmpt.CurrentSpace is ServerMOBASpace room
            && ReferenceEquals(room.CurrentBattle, this);
    }

    internal void ReceiveInput(ServerMOBAAvatar avatar, byte[] message)
    {
        Input.Receive(avatar, _scheduler!.GetNextInputFrameID(), message);
    }

    // 只有显式指定目录才录制。磁盘错误结束本局录制，不中断权威对战或网络同步。
    private void StartRecording()
    {
        var directory = Environment.GetEnvironmentVariable("MOBA_REPLAY_DIR");
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }
        try
        {
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"{BattleId:N}.json");
            Recorder = new BattleRecorder(Battle, new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536));
        }
        catch (Exception ex)
        {
            DELogger.Error(nameof(ServerBattle), $"Cannot start replay for {BattleId}: {ex.Message}");
        }
    }

    internal void RecordFrame()
    {
        try
        {
            Recorder?.EndFrame();
        }
        catch (Exception ex)
        {
            DELogger.Error(nameof(ServerBattle), $"Stopped replay for {BattleId} at {CurrentFrameID}: {ex.Message}");
            CloseRecording();
        }
    }

    private void CloseRecording()
    {
        try
        {
            Recorder?.Dispose();
        }
        catch (Exception ex)
        {
            DELogger.Error(nameof(ServerBattle), $"Cannot finalize replay for {BattleId}: {ex.Message}");
        }
        Recorder = null;
    }

    private void OnFixedTick(FixedFrameContext context)
    {
        Battle.FixedTick(context);
        FrameStateSync.AfterFixedTick(this, _scheduler!.GetFrameTimeUs(context.FrameID));
        _onFixedTick?.Invoke(context);
    }

    /// <summary>停止本局调度，清除主控关系并释放碰撞世界。</summary>
    internal void UnInit()
    {
        _onFixedTick = null;
        try
        {
            _scheduler?.Stop();
        }
        finally
        {
            _scheduler = null;
            CloseRecording();
            FrameStateSync.UnInit();
#if DEBUG
            AttributeCommands.Clear();
#endif
            Players.UnInit();
            InitPayload = Array.Empty<byte>();
            BattleId = Guid.Empty;
            Battle.UnInit();
        }
    }
}
