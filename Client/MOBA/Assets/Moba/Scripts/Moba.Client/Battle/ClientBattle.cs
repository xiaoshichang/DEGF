using System;
using System.Diagnostics;
using Assets.Scripts.DE.Client.Network;
using FixedTick;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>联机由预测时间轴驱动，本地空局由固定时钟驱动。每轮只更新一次表现。</summary>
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
            Prediction = new ClientBattlePrediction(this);
        }

        public Guid BattleId { get; private set; }
        public BattleInstance Battle { get; } = new BattleInstance();
        public ClientBattlePlayers Players { get; } = new ClientBattlePlayers();
        public ClientBattleInput Input { get; }
        public ClientBattleTimeline Timeline { get; } = new ClientBattleTimeline();
        public ClientBattleNetworkStats NetworkStats => Timeline.NetworkStats;
        public ClientBattleFrameStateSync FrameStateSync { get; }
        public ClientBattlePrediction Prediction { get; }
        public BattlePresentation Presentation { get; } = new BattlePresentation();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal ClientBattleTrafficStats Traffic { get; } = new();
        internal BattleMovementTrace MovementTrace { get; } = new BattleMovementTrace();
#endif
        public int FrameRate => _clock.FrameRate;
        public ulong CurrentFrameID => Battle.CurrentFrameID;
        public long PendingFrames => Timeline.IsInitialized ? Prediction.PendingFrames : _clock.PendingFrames;
        public double InterpolationAlpha => Timeline.IsInitialized ? Prediction.InterpolationAlpha : _clock.InterpolationAlpha;

        /// <summary>初始化共享模拟和表现绑定，准备完成后开始累计本局时间。</summary>
        internal void Init(BattleInitData initData, Guid localAvatarId, NetworkClock clock, Action<FixedFrameContext> onFixedTick)
        {
            BattleId = initData.BattleId;
            try
            {
                Battle.Init(initData, BattleSceneView.LoadMap(), BattleEntitySimulationMode.Proxy);
                FrameStateSync.Init();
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

        /// <summary>联机先提交整批快照，再更新目标。没有预测步时仍推进输入确认和远端播放。</summary>
        internal void Update()
        {
            long now = Stopwatch.GetTimestamp();
            long elapsed = now - _lastTimestamp;
            _lastTimestamp = now;

            if (Timeline.IsInitialized)
            {
                double deltaTime = (double)elapsed / Stopwatch.Frequency;
                Timeline.BeginUpdate(deltaTime, Input.LastSentCommandSeq);
                FrameStateSync.ApplyPending();
                Timeline.Advance(deltaTime, FrameStateSync);
                Input.UpdateMovement();
                Presentation.Correction.Advance((float)deltaTime);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Traffic.Update();
                MovementTrace.BeginUpdate();
#endif
                Prediction.Advance(MaxFramesPerUpdate);
            }
            else
            {
                _clock.Advance(elapsed);
                for (int i = 0; i < MaxFramesPerUpdate && _clock.TryConsumeFrame(out var context); ++i)
                {
                    Battle.FixedTick(context);
                    if (!AfterForwardStep(context))
                    {
                        return;
                    }
                }
            }
            if (Battle.IsInitialized)
            {
                Presentation.Render(Timeline, FrameStateSync, Prediction, (float)InterpolationAlpha);
            }
        }

        // 正向推进才通知外部。回调若结束当前对局，不再补帧或采样姿态。
        internal bool AfterForwardStep(FixedFrameContext context)
        {
            _onFixedTick?.Invoke(context);
            if (!Battle.IsInitialized)
            {
                return false;
            }
            Presentation.CaptureLocalBindings();
            return true;
        }

        /// <summary>解除本局回调、视图和主控关系后释放共享系统。</summary>
        internal void UnInit()
        {
            _onFixedTick = null;
            _clock.Reset();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            MovementTrace.Clear();
#endif
            Presentation.UnInit();
            Prediction.UnInit();
            Timeline.UnInit();
            FrameStateSync.UnInit();
            Input.UnInit();
            Players.UnInit();
            BattleId = Guid.Empty;
            Battle.UnInit();
        }
    }
}
