using FixedTick;
using Moba.Battle;

namespace Moba;

/// <summary>单局输入入口。Game 线程收包时只入队，资源恢复后按主控单位编号消费。</summary>
public sealed class ServerBattleInput : BattleSystem
{
    private readonly Dictionary<Guid, PlayerInputQueue> _queues = new();
    private PlayerInputQueue[]? _ordered;

    internal ServerBattleInput()
    {
    }

    internal void AddPlayer(ServerMOBAAvatar avatar, BattleEntityId entityId)
    {
        bool IsCurrentSession(ulong id) => avatar.IsInitialized && !avatar.IsLoggingOut && avatar.SessionCmpt.IsClientReady
            && avatar.SessionCmpt.ClientSessionId == id;
        Action<Guid, uint, BattleCommandResult, BattleTargetResult?>? report = null;
#if DEBUG
        report = avatar.ReportBattleTarget;
#endif
        _queues.Add(avatar.Guid, new PlayerInputQueue(entityId, IsCurrentSession, report));
        _ordered = null;
    }

    internal BattleEntityId RemovePlayer(Guid avatarId)
    {
        // 当前帧的遍历快照仍可能持有该队列，必须同时撤销待执行指令。
        var queue = _queues[avatarId];
        queue.Clear();
        _queues.Remove(avatarId);
        _ordered = null;
        return queue.EntityId;
    }

    internal void Receive(ServerMOBAAvatar avatar, ulong earliestFrameID, byte[] message)
    {
        if (BattleInputCodec.TryDecode(message, out var input))
        {
            _queues[avatar.Guid].Enqueue(avatar.SessionCmpt.ClientSessionId, earliestFrameID, input);
        }
    }

    public override void FixedTick(in FixedFrameContext context)
    {
        var intents = Battle.GetSystem<BattleIntentSystem>();
        // 只在绑定变化后重建顺序，处理回调中的解绑不改变本次遍历。
        _ordered ??= _queues.Values.OrderBy(queue => queue.EntityId.Value).ToArray();
        foreach (var queue in _ordered)
        {
            queue.Process(context, intents);
        }
    }

    /// <summary>仅查询当前有效会话的累计处理进度。零表示该会话尚无已处理指令。</summary>
    public bool TryGetInputProgress(Guid avatarId, ulong sessionId, out uint commandSeq, out sbyte margin)
    {
        commandSeq = 0;
        margin = BattleFrameSnapshot.NoInputMargin;
        return _queues.TryGetValue(avatarId, out var queue) && queue.TryGetProgress(sessionId, out commandSeq, out margin);
    }

    /// <summary>解除本局指令绑定，清空未执行输入。</summary>
    protected override void OnUnInit()
    {
        foreach (var queue in _queues.Values)
        {
            queue.Clear();
        }
        _queues.Clear();
        _ordered = null;
        base.OnUnInit();
    }
}
