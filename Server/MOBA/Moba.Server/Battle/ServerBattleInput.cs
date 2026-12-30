using Moba.Battle;

namespace Moba;

/// <summary>单局输入入口。Game 线程收包时只入队，资源恢复后按主控单位编号消费。</summary>
public sealed class ServerBattleInput : BattleSystem
{
    private readonly Dictionary<Guid, PlayerInputQueue> _queues = new();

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
        var queue = new PlayerInputQueue(entityId, IsCurrentSession, report);
        Battle.GetSystem<BattleControllerSystem>().Bind(entityId, new PlayerController(queue));
        _queues.Add(avatar.Guid, queue);
    }

    internal void RemovePlayer(Guid avatarId)
    {
        var queue = _queues[avatarId];
        _queues.Remove(avatarId);
        Battle.GetSystem<BattleControllerSystem>().Unbind(queue.EntityId);
    }

    internal void Receive(ServerMOBAAvatar avatar, ulong earliestFrameID, byte[] message)
    {
        if (BattleInputCodec.TryDecode(message, out var input))
        {
            _queues[avatar.Guid].Enqueue(avatar.SessionCmpt.ClientSessionId, earliestFrameID, input);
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
        _queues.Clear();
        base.OnUnInit();
    }
}
