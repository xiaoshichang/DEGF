using FixedTick;
using Moba.Battle;
using Moba.Timing;

namespace Moba;

/// <summary>单局服务端驱动，在房间所在的 Game 线程上运行权威模拟。</summary>
public sealed class ServerBattle
{
    private readonly BattleEntityIdAllocator _entityIds = new();
    private readonly BattlePlayerBindings _players = new();
    private FixedTickScheduler? _scheduler;
    private Action<FixedTickContext>? _onFixedTick;

    internal ServerBattle()
    {
    }

    public Guid BattleId { get; private set; }
    public BattleInstance Battle { get; } = new BattleInstance();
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
        return _entityIds.Allocate();
    }

    /// <summary>只允许当前房间成员与本局已分配的实体编号建立主控关系。</summary>
    public void BindPlayer(ServerMOBAAvatar avatar, BattleEntityId entityId)
    {
        if (!IsMember(avatar))
        {
            throw new InvalidOperationException("The Avatar is not a member of this battle's room.");
        }
        if (!_entityIds.IsAllocated(entityId))
        {
            throw new ArgumentOutOfRangeException(nameof(entityId), "The entity ID has not been allocated in this battle.");
        }
        _players.Bind(avatar.Guid, entityId);
    }

    private bool IsMember(ServerMOBAAvatar avatar)
    {
        return avatar is { IsInitialized: true } && avatar.SpaceCmpt.CurrentSpace is ServerMOBASpace room
            && ReferenceEquals(room.CurrentBattle, this);
    }

    /// <summary>从已认证的 RPC 所属 Avatar 解析执行者，拒绝其他房间和旧局的输入。</summary>
    public bool TryGetControlledEntityId(Guid battleId, ServerMOBAAvatar avatar, out BattleEntityId entityId)
    {
        entityId = default;
        return battleId == BattleId && IsMember(avatar) && _players.TryGetEntityId(avatar.Guid, out entityId);
    }

    public bool TryGetAvatarId(BattleEntityId entityId, out Guid avatarId) => _players.TryGetAvatarId(entityId, out avatarId);

    public bool UnbindPlayer(Guid avatarId) => _players.Unbind(avatarId);

    /// <summary>在 Game 线程同步交付已校验的输入。订阅者负责解码和入队，逻辑帧负责执行。</summary>
    public event Action<Guid, ulong, BattleEntityId, ReadOnlyMemory<byte>>? InputReceived;

    internal void ReceiveInput(Guid avatarId, ulong sessionId, BattleEntityId entityId, byte[] payload)
    {
        InputReceived?.Invoke(avatarId, sessionId, entityId, payload);
    }

    /// <summary>只向本局所在房间的指定成员投递状态，允许在建立主控关系前发送完整状态。</summary>
    public bool SendState(ServerMOBAAvatar recipient, byte[] payload)
    {
        return BattleMessageLimits.IsValidState(payload) && IsMember(recipient) && !recipient.IsLoggingOut
            && recipient.SendBattleState(BattleId, payload);
    }

    private void OnFixedTick(FixedTickContext context)
    {
        Battle.FixedTick(context);
        _onFixedTick?.Invoke(context);
    }

    /// <summary>停止本局调度，清除主控关系并释放碰撞世界。</summary>
    internal void UnInit()
    {
        _onFixedTick = null;
        InputReceived = null;
        try
        {
            _scheduler?.Stop();
        }
        finally
        {
            _scheduler = null;
            _players.Clear();
            BattleId = Guid.Empty;
            Battle.UnInit();
        }
    }
}
