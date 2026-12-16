using FixedTick;
using Moba.Battle;
using Moba.Timing;

namespace Moba;

/// <summary>单局服务端驱动，在房间所在的 Game 线程上运行权威模拟。</summary>
public sealed class ServerBattle
{
    private readonly FixedTickScheduler _scheduler;
    private Action<FixedTickContext>? _onFixedTick;

    internal ServerBattle(Guid roomId, Action<FixedTickContext>? onFixedTick, Action onFailure)
    {
        _onFixedTick = onFixedTick;
        _scheduler = new FixedTickScheduler(roomId, BattleInstance.TickRate, OnFixedTick, onFailure);
        _scheduler.Start();
    }

    public BattleInstance Battle { get; } = new BattleInstance();
    public ulong CurrentTick => Battle.CurrentTick;
    public long PendingTicks => _scheduler.PendingTicks;

    private void OnFixedTick(FixedTickContext context)
    {
        Battle.FixedTick(context);
        _onFixedTick?.Invoke(context);
    }

    /// <summary>停止本局的唤醒和补帧，解除帧末通知。</summary>
    internal void End()
    {
        _scheduler.Stop();
        _onFixedTick = null;
    }
}
