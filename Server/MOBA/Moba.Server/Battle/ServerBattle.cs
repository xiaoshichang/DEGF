using FixedTick;
using Moba.Battle;
using Moba.Timing;

namespace Moba;

/// <summary>单局服务端驱动，在房间所在的 Game 线程上运行权威模拟。</summary>
public sealed class ServerBattle
{
    private FixedTickScheduler? _scheduler;
    private Action<FixedTickContext>? _onFixedTick;

    internal ServerBattle()
    {
        Players = new ServerBattlePlayers(this);
    }

    public Guid BattleId { get; private set; }
    public BattleInstance Battle { get; } = new BattleInstance();
    public ServerBattlePlayers Players { get; }
    public ServerBattleInput Input { get; } = new();
    internal BattleEntityIdAllocator EntityIds { get; } = new();
    public ulong CurrentTick => Battle.CurrentTick;
    public long PendingTicks => _scheduler?.PendingTicks ?? 0;

    /// <summary>先初始化共享模拟，再启动本局定时调度。启动失败时撤销已完成的初始化。</summary>
    internal void Init(Guid roomId, Guid battleId, Action<FixedTickContext>? onFixedTick, Action onFailure)
    {
        BattleId = battleId;
        Battle.Init();
        try
        {
            _onFixedTick = onFixedTick;
            _scheduler = new FixedTickScheduler(roomId, BattleInstance.TickRate, OnFixedTick, onFailure);
            _scheduler.Start();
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

    /// <summary>只向本局所在房间的指定成员投递状态，允许在建立主控关系前发送完整状态。</summary>
    public bool SendState(ServerMOBAAvatar recipient, byte[] payload)
    {
        return BattleMessageLimits.IsValidState(payload) && IsMember(recipient) && !recipient.IsLoggingOut
            && recipient.SendBattleState(BattleId, payload);
    }

    internal void ReceiveInput(ServerMOBAAvatar avatar, byte[] message)
    {
        Input.Receive(avatar, _scheduler!.GetNextInputTick(), message);
    }

    private void OnFixedTick(FixedTickContext context)
    {
        Input.ProcessInputs(context);
        if (!Battle.IsInitialized)
        {
            return;
        }
        Battle.FixedTick(context);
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
            Input.UnInit();
            Players.UnInit();
            BattleId = Guid.Empty;
            Battle.UnInit();
        }
    }
}
