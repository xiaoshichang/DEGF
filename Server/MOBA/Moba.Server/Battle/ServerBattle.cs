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
    }

    public BattleInstance Battle { get; } = new BattleInstance();
    public ulong CurrentTick => Battle.CurrentTick;
    public long PendingTicks => _scheduler?.PendingTicks ?? 0;

    /// <summary>先初始化共享模拟，再启动本局定时调度。启动失败时撤销已完成的初始化。</summary>
    internal void Init(Guid roomId, Action<FixedTickContext>? onFixedTick, Action onFailure)
    {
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

    private void OnFixedTick(FixedTickContext context)
    {
        Battle.FixedTick(context);
        _onFixedTick?.Invoke(context);
    }

    /// <summary>停止本局的唤醒和补帧，解除帧末通知并释放碰撞世界。</summary>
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
            Battle.UnInit();
        }
    }
}
