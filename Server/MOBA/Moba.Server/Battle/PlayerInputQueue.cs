using FixedTick;
using Moba.Battle;

namespace Moba;

/// <summary>一名已绑定玩家的 FIFO。可靠有序链路上不等待缺号，不重排，也不重传。</summary>
internal sealed class PlayerInputQueue
{
    private const int Capacity = 64;
    private readonly Func<ulong, bool> _isCurrentSession;
    private readonly Action<Guid, uint, BattleCommandResult, BattleTargetResult?>? _report;
    private readonly Queue<(ulong ScheduledFrameID, BattleInput Input, sbyte Margin)> _pending = new(Capacity);
    private ulong _sessionId;
    private bool _stopPreviousSession;
    private uint _lastReceivedSeq;
    private ulong _lastEligibleFrameID;
    private uint _lastProcessedSeq;
    private sbyte _lastMargin = BattleFrameSnapshot.NoInputMargin;

    public PlayerInputQueue(BattleEntityId entityId, Func<ulong, bool> isCurrentSession,
        Action<Guid, uint, BattleCommandResult, BattleTargetResult?>? report = null)
    {
        _isCurrentSession = isCurrentSession;
        _report = report;
        EntityId = entityId;
    }

    public BattleEntityId EntityId { get; }

    public void Enqueue(ulong sessionId, ulong earliestFrameID, BattleInput input)
    {
        if (_sessionId != sessionId)
        {
            // 新会话可能在旧会话失效后的首次逻辑步之前就发来指令。收包只换队列，停步留给模拟。
            _stopPreviousSession = _sessionId != 0;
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
            ulong latest = earliestFrameID + BattleInput.MaxFutureFrames;
            // 只测收包时的余量。调度裁剪、队首等待和每帧处理预算都不能影响反馈。
            ulong target = input.TargetFrameID;
            sbyte margin = BattleFrameSnapshot.NoInputMargin;
            if (target != 0 && target <= latest)
            {
                margin = target >= earliestFrameID
                    ? (sbyte)(target - earliestFrameID)
                    : (sbyte)-(int)Math.Min(earliestFrameID - target, 127UL);
            }
            _pending.Enqueue((Math.Clamp(target, earliestFrameID, latest), input, margin));
        }
    }

    public void Process(FixedFrameContext context, BattleIntentSystem intents)
    {
        if (_sessionId == 0)
        {
            return;
        }
        bool valid = _isCurrentSession(_sessionId);
        if (_stopPreviousSession || !valid)
        {
            intents.ClearControl(EntityId);
            _stopPreviousSession = false;
        }
        if (!valid)
        {
            Clear();
            return;
        }

        // 建议帧可能倒退，仍只检查队首。后续指令到期也不能越过前面的操作。
        for (int i = 0; i < BattleInput.MaxCommandsPerFrame && _pending.TryPeek(out var next) && next.ScheduledFrameID <= context.FrameID; ++i)
        {
            _pending.Dequeue();
            // 执行者来自玩家绑定。业务拒绝也推进累计确认，不能重试或阻塞后续指令。
            var result = intents.ProcessInput(EntityId, next.Input, out var target);
            _lastProcessedSeq = next.Input.CommandSeq;
            _lastMargin = next.Margin;
#if DEBUG
            if (next.Input.CommandType != (byte)BattleCommandType.MoveDirection)
            {
                _report?.Invoke(intents.Battle.GetSystem<BattleInitDataSystem>().BattleId, next.Input.CommandSeq, result, target);
            }
#endif
        }

        // 后续被拒绝的指令也要确认，但不能跨过排队中的输入，或提前在积压帧中确认。
        if (_pending.Count == 0 && _lastProcessedSeq != _lastReceivedSeq && _lastEligibleFrameID <= context.FrameID)
        {
            _lastProcessedSeq = _lastReceivedSeq;
            _lastMargin = BattleFrameSnapshot.NoInputMargin;
        }
    }

    public bool TryGetProgress(ulong sessionId, out uint commandSeq, out sbyte margin)
    {
        commandSeq = 0;
        margin = BattleFrameSnapshot.NoInputMargin;
        if (!_isCurrentSession(sessionId))
        {
            return false;
        }
        if (_sessionId == sessionId)
        {
            commandSeq = _lastProcessedSeq;
            margin = _lastMargin;
        }
        return true;
    }

    public void Clear()
    {
        _pending.Clear();
        _sessionId = 0;
        _lastReceivedSeq = 0;
        _lastProcessedSeq = 0;
        _lastMargin = BattleFrameSnapshot.NoInputMargin;
        _lastEligibleFrameID = 0;
    }
}
