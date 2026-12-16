using System.Diagnostics;
using DE.Server.NativeBridge;
using FixedTick;

namespace Moba.Timing;

/// <summary>在 Game 线程上用一次性定时器驱动单场战斗的逻辑帧。</summary>
internal sealed class FixedTickScheduler
{
    private const int MaxTicksPerWake = 4;
    private readonly Guid _spaceId;
    private readonly FixedTickClock _clock;
    private readonly Action<FixedTickContext> _onFixedTick;
    private readonly Action _onTimer;
    private Action? _onFailure;
    private long _lastTimestamp;
    private ulong _timerId;

    public FixedTickScheduler(Guid spaceId, int tickRate, Action<FixedTickContext> onFixedTick, Action onFailure)
    {
        _spaceId = spaceId;
        _clock = new FixedTickClock(tickRate, Stopwatch.Frequency);
        _onFixedTick = onFixedTick;
        _onFailure = onFailure;
        _onTimer = OnTimer;
    }

    public ulong CurrentTick => _clock.CurrentTick;
    public long PendingTicks => _clock.PendingTicks;
    public bool IsRunning { get; private set; }

    public void Start()
    {
        if (IsRunning)
        {
            return;
        }

        _lastTimestamp = Stopwatch.GetTimestamp();
        ScheduleNext();
        IsRunning = true;
    }

    public void Stop()
    {
        IsRunning = false;
        _onFailure = null;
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
            long now = Stopwatch.GetTimestamp();
            _clock.Advance(now - _lastTimestamp);
            _lastTimestamp = now;

            for (int i = 0; i < MaxTicksPerWake && _clock.TryConsumeTick(out var context); ++i)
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
            // 已结束的旧局可能在回调中开启了新局，不能再通知房间结束当前战斗。
            var onFailure = _onFailure;
            Stop();
            onFailure?.Invoke();
            DELogger.Error(nameof(FixedTickScheduler), $"Fixed tick stopped for space {_spaceId} at tick {CurrentTick}. {exception}");
        }
    }

    private void ScheduleNext()
    {
        // 扣除本次回调耗时，正等待向上取整到毫秒。积压或已到期时交回事件循环再补帧。
        long remaining = _clock.TimeUntilNextTick - (Stopwatch.GetTimestamp() - _lastTimestamp);
        int delayMilliseconds = remaining <= 0 ? 0 : (int)(1 + (remaining * 1000 - 1) / _clock.Frequency);
        _timerId = DETimer.AddTimer(delayMilliseconds, _onTimer);
    }
}
