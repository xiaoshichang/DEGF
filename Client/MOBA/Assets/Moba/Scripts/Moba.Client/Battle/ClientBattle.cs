using System;
using System.Diagnostics;
using FixedTick;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>单局客户端驱动，按本地时间推进共享模拟，并在每个渲染帧更新表现。</summary>
    public sealed class ClientBattle
    {
        private const int MaxTicksPerUpdate = 4;
        private readonly FixedTickClock _clock = new FixedTickClock(BattleInstance.TickRate, Stopwatch.Frequency);
        private Action<FixedTickContext> _onFixedTick;
        private long _lastTimestamp;
        private bool _ended;

        internal ClientBattle(Action<FixedTickContext> onFixedTick)
        {
            _onFixedTick = onFixedTick;
            _lastTimestamp = Stopwatch.GetTimestamp();
        }

        public BattleInstance Battle { get; } = new BattleInstance();
        public BattlePresentation Presentation { get; } = new BattlePresentation();
        public int TickRate => _clock.TickRate;
        public ulong CurrentTick => Battle.CurrentTick;
        public long PendingTicks => _clock.PendingTicks;
        public double InterpolationAlpha => _clock.InterpolationAlpha;

        /// <summary>先按固定步长推进模拟并采样，再对最近两步插值一次，零逻辑步时仍更新表现。</summary>
        internal void Update()
        {
            long now = Stopwatch.GetTimestamp();
            _clock.Advance(now - _lastTimestamp);
            _lastTimestamp = now;

            for (int i = 0; i < MaxTicksPerUpdate && _clock.TryConsumeTick(out var context); ++i)
            {
                Battle.FixedTick(context);
                _onFixedTick?.Invoke(context);
                // 帧末回调可能结束本局，甚至已在同一房间开启下一局。
                if (_ended)
                {
                    return;
                }
                Presentation.CaptureTick();
            }
            Presentation.Interpolate((float)InterpolationAlpha);
        }

        /// <summary>释放本局持有的模拟回调及视图引用，场景对象仍由创建方销毁。</summary>
        internal void End()
        {
            _ended = true;
            _onFixedTick = null;
            Presentation.End();
        }
    }
}
