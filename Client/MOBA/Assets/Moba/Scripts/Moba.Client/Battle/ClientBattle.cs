using System;
using System.Diagnostics;
using Assets.Scripts.DE.Client.Network;
using FixedTick;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>单局客户端驱动，按本地时间推进共享模拟，并在每个渲染帧更新表现。</summary>
    public sealed class ClientBattle
    {
        private const int MaxFramesPerUpdate = 4;
        private readonly FixedTickClock _clock = new FixedTickClock(BattleInstance.FrameRate, Stopwatch.Frequency);
        private Action<FixedFrameContext> _onFixedTick;
        private long _lastTimestamp;

        internal ClientBattle()
        {
            Input = new ClientBattleInput(this);
            FrameStateSync = new ClientBattleFrameStateSync(this);
        }

        public Guid BattleId { get; private set; }
        public BattleInstance Battle { get; } = new BattleInstance();
        public ClientBattlePlayers Players { get; } = new ClientBattlePlayers();
        public ClientBattleInput Input { get; }
        public ClientBattleTimeline Timeline { get; } = new ClientBattleTimeline();
        public ClientBattleFrameStateSync FrameStateSync { get; }
        public BattlePresentation Presentation { get; } = new BattlePresentation();
        public int FrameRate => _clock.FrameRate;
        public ulong CurrentFrameID => Battle.CurrentFrameID;
        public long PendingFrames => _clock.PendingFrames;
        public double InterpolationAlpha => _clock.InterpolationAlpha;

        /// <summary>初始化共享模拟和表现绑定，准备完成后开始累计本局时间。</summary>
        internal void Init(BattleInitData initData, Guid localAvatarId, NetworkClock clock, Action<FixedFrameContext> onFixedTick)
        {
            BattleId = initData.BattleId;
            try
            {
                Battle.Init(initData, BattleSceneView.LoadMap(), simulateMovement: false);
                FrameStateSync.ApplyState = new BattleMovementCodec(Battle).Apply;
                Players.Init(localAvatarId, initData.Heroes);
                if (initData.Heroes.Count != 0)
                {
                    Timeline.Init(initData.BattleStartTimeUs, clock);
                }
                Presentation.Init(this);
                _onFixedTick = onFixedTick;
                _lastTimestamp = Stopwatch.GetTimestamp();
            }
            catch
            {
                UnInit();
                throw;
            }
        }

        /// <summary>先应用权威帧并按固定步长推进模拟。每个渲染帧只按时间轴播放一次。</summary>
        internal void Update()
        {
            long now = Stopwatch.GetTimestamp();
            long elapsed = now - _lastTimestamp;
            _clock.Advance(elapsed);
            _lastTimestamp = now;

            for (int i = 0; i < MaxFramesPerUpdate && _clock.TryConsumeFrame(out var context); ++i)
            {
                FrameStateSync.BeforeFixedTick();
                if (!Battle.IsInitialized)
                {
                    return;
                }
                Battle.FixedTick(context);
                _onFixedTick?.Invoke(context);
                // 结束战斗后不再补帧或采样姿态。
                if (!Battle.IsInitialized)
                {
                    return;
                }
                Presentation.CaptureLocalBindings();
            }
            Timeline.Advance((double)elapsed / Stopwatch.Frequency, FrameStateSync);
            Presentation.Render(Timeline, FrameStateSync, (float)InterpolationAlpha);
        }

        /// <summary>解除本局回调、视图和主控关系后释放共享系统。</summary>
        internal void UnInit()
        {
            _onFixedTick = null;
            _clock.Reset();
            Presentation.UnInit();
            Timeline.UnInit();
            FrameStateSync.UnInit();
            Input.UnInit();
            Players.UnInit();
            BattleId = Guid.Empty;
            Battle.UnInit();
        }
    }
}
