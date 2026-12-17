using FixedTick;
using Moba.Battle;

namespace Moba;

/// <summary>一名已绑定玩家的 FIFO。可靠有序链路上不等待缺号，不重排，也不重传。</summary>
internal sealed class PlayerInputQueue
{
    private const int Capacity = 64;
    private const int MaxCommandsPerFrame = 8;
    private const ulong MaxFutureFrames = 4;
    private readonly ServerMOBAAvatar _avatar;
    private readonly Queue<(ulong ScheduledFrameID, BattleInput Input)> _pending = new(Capacity);
    private ulong _sessionId;
    private uint _lastReceivedSeq;
    private ulong _lastEligibleFrameID;
    private uint _lastProcessedSeq;

    public PlayerInputQueue(ServerMOBAAvatar avatar, BattleEntityId entityId)
    {
        _avatar = avatar;
        EntityId = entityId;
    }

    public BattleEntityId EntityId { get; }

    private bool IsCurrentSession(ulong sessionId) =>
        _avatar.IsInitialized && !_avatar.IsLoggingOut && _avatar.SessionCmpt.IsClientReady
        && _avatar.SessionCmpt.ClientSessionId == sessionId;

    public void Enqueue(ulong sessionId, ulong earliestFrameID, BattleInput input)
    {
        if (_sessionId != sessionId)
        {
            Clear();
            _sessionId = sessionId;
        }
        if (input.CommandSeq <= _lastReceivedSeq)
        {
            return;
        }

        _lastReceivedSeq = input.CommandSeq;
        _lastEligibleFrameID = earliestFrameID;
        // 队满拒绝只受收包时刻下限约束，不为被拒绝的未来目标延后确认。
        if (_pending.Count < Capacity)
        {
            // 零和迟到目标都取收包下限。窗口从服务器下限起算，客户端不能无限阻塞队首。
            ulong scheduledFrameID = Math.Clamp(input.TargetFrameID, earliestFrameID, earliestFrameID + MaxFutureFrames);
            _pending.Enqueue((scheduledFrameID, input));
        }
    }

    public void Process(FixedFrameContext context, Action<FixedFrameContext, BattleEntityId, BattleInput>? handler)
    {
        if (_sessionId == 0)
        {
            return;
        }
        if (!IsCurrentSession(_sessionId))
        {
            Clear();
            return;
        }

        // 建议帧可能倒退，仍只检查队首。后续指令到期也不能越过前面的操作。
        for (int i = 0; i < MaxCommandsPerFrame && _pending.TryPeek(out var next) && next.ScheduledFrameID <= context.FrameID; ++i)
        {
            _pending.Dequeue();
            handler?.Invoke(context, EntityId, next.Input);
            _lastProcessedSeq = next.Input.CommandSeq;
        }

        // 后续被拒绝的指令也要确认，但不能跨过排队中的输入，或提前在积压帧中确认。
        if (_pending.Count == 0 && _lastEligibleFrameID <= context.FrameID)
        {
            _lastProcessedSeq = _lastReceivedSeq;
        }
    }

    public bool TryGetProgress(ulong sessionId, out uint commandSeq)
    {
        commandSeq = 0;
        if (!IsCurrentSession(sessionId))
        {
            return false;
        }
        if (_sessionId == sessionId)
        {
            commandSeq = _lastProcessedSeq;
        }
        return true;
    }

    public void Clear()
    {
        _pending.Clear();
        _sessionId = 0;
        _lastReceivedSeq = 0;
        _lastProcessedSeq = 0;
        _lastEligibleFrameID = 0;
    }
}
