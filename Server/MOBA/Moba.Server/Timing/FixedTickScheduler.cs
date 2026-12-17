using DE.Server.NativeBridge;
using DE.Share.Foundation;
using FixedTick;

namespace Moba.Timing;

/// <summary>在 Game 线程上用一次性定时器驱动单场战斗的逻辑帧。</summary>
internal sealed class FixedTickScheduler
{
    private const int MaxFramesPerWake = 4;
    private readonly Guid _spaceId;
    private readonly FixedTickClock _clock;
    private readonly Action<FixedFrameContext> _onFixedTick;
    private readonly Action _onTimer;
    private readonly Action _onFailure;
    private long _battleStartTimeUs;
    private long _lastTimeUs;
    private ulong _timerId;

    public FixedTickScheduler(Guid spaceId, int frameRate, Action<FixedFrameContext> onFixedTick, Action onFailure)
    {
        _spaceId = spaceId;
        _clock = new FixedTickClock(frameRate, 1_000_000);
        _onFixedTick = onFixedTick;
        _onFailure = onFailure;
        _onTimer = OnTimer;
    }

    public ulong CurrentFrameID => _clock.CurrentFrameID;
    public long PendingFrames => _clock.PendingFrames;
    public bool IsRunning { get; private set; }

    public void Start(long battleStartTimeUs)
    {
        if (IsRunning)
        {
            return;
        }

        // 初始化消耗的时间也属于本局，首次唤醒时一并计入。
        _battleStartTimeUs = battleStartTimeUs;
        _lastTimeUs = _battleStartTimeUs;
        ScheduleNext();
        IsRunning = true;
    }

    /// <summary>按实际收包时刻计算下一帧。积压的历史帧不能提前消费刚收到的指令。</summary>
    public ulong GetNextInputFrameID()
    {
        long elapsed = MonotonicTime.NowMicroseconds - _battleStartTimeUs;
        ulong elapsedFrames = (ulong)((Int128)elapsed * _clock.FrameRate / _clock.Frequency);
        return checked(Math.Max(CurrentFrameID, elapsedFrames) + 1);
    }

    /// <summary>以开局包中的 Game 单调时间为起点。补帧时按理论帧边界计算，不采样发送时间。</summary>
    public long GetFrameTimeUs(ulong frameID)
    {
        return checked((long)(_battleStartTimeUs + (Int128)frameID * _clock.Frequency / _clock.FrameRate));
    }

    public void Stop()
    {
        IsRunning = false;
        if (_timerId != 0)
        {
            DETimer.CancelTimer(_timerId);
            _timerId = 0;
        }
    }

    private void OnTimer()
    {
        // 一次性定时器在回调前已移除，回调内结束战斗只需阻止后续调度。
        _timerId = 0;
        try
        {
            long now = MonotonicTime.NowMicroseconds;
            long elapsed = now - _lastTimeUs;
            _clock.Advance(elapsed);
            _lastTimeUs = now;
            if (elapsed >= _clock.Frequency)
            {
                DELogger.Warn(nameof(FixedTickScheduler),
                    $"Space {_spaceId} woke after {elapsed / 1000} ms at frame {CurrentFrameID}, {PendingFrames} frames pending.");
            }

            for (int i = 0; i < MaxFramesPerWake && _clock.TryConsumeFrame(out var context); ++i)
            {
                _onFixedTick(context);
                if (!IsRunning)
                {
                    return;
                }
            }

            ScheduleNext();
        }
        catch (Exception exception)
        {
            // 由房间统一结束战斗，UnInit 负责停止调度。
            _onFailure();
            DELogger.Error(nameof(FixedTickScheduler), $"Fixed step scheduler stopped for space {_spaceId} at frame {CurrentFrameID}. {exception}");
        }
    }

    private void ScheduleNext()
    {
        // 扣除本次回调耗时，正等待向上取整到毫秒。积压或已到期时交回事件循环再补帧。
        long remaining = _clock.TimeUntilNextFrame - (MonotonicTime.NowMicroseconds - _lastTimeUs);
        int delayMilliseconds = remaining <= 0 ? 0 : (int)((remaining + 999) / 1000);
        _timerId = DETimer.AddTimer(delayMilliseconds, _onTimer);
    }
}
