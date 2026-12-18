using FixedTick;
using Moba.Battle;
using Moba.Timing;

namespace Moba;

/// <summary>单局服务端驱动，在房间所在的 Game 线程上运行权威模拟。</summary>
public sealed class ServerBattle
{
    private static readonly BattleNavigationMap Lane = LoadLane();
    private FixedTickScheduler? _scheduler;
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
    public ServerBattleFrameStateSync FrameStateSync { get; } = new();
    internal byte[] InitPayload { get; private set; } = Array.Empty<byte>();
    internal BattleEntityIdAllocator EntityIds { get; } = new();
    public ulong CurrentFrameID => Battle.CurrentFrameID;
    public long PendingFrames => _scheduler?.PendingFrames ?? 0;

    /// <summary>先初始化共享模拟，再启动本局定时调度。启动失败时撤销已完成的初始化。</summary>
    internal void Init(ServerMOBASpace room, BattleInitData initData,
        Action<FixedFrameContext>? onFixedTick, Action onFailure)
    {
        InitPayload = BattleInitDataCodec.Encode(initData);
        BattleId = initData.BattleId;
        try
        {
            Battle.Init(initData, Lane, BattleEntitySimulationMode.Authority);
            Input.CommandHandler = Battle.GetSystem<BattleMovementSystem>().ProcessCommand;
            FrameStateSync.CaptureState = new BattleFrameStateCodec(Battle).Capture;
            Players.Init(room, initData.Heroes);
            _onFixedTick = onFixedTick;
            FrameStateSync.Init(room);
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

    private void OnFixedTick(FixedFrameContext context)
    {
        Input.ProcessInputs(context, Battle.GetSystem<BattleMovementSystem>());
        if (!Battle.IsInitialized)
        {
            return;
        }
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
            FrameStateSync.UnInit();
            Input.UnInit();
            Players.UnInit();
            InitPayload = Array.Empty<byte>();
            BattleId = Guid.Empty;
            Battle.UnInit();
        }
    }
}
