using System;
using System.Diagnostics;
using System.IO;
using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Network;
using FixedTick;
using Moba.Battle;
using Moba.Share.Data;

namespace Moba.Client
{
    /// <summary>联机由预测时间轴驱动，本地空局由固定时钟驱动。每轮只更新一次表现。</summary>
    public sealed class ClientBattle
    {
        private const int MaxFramesPerUpdate = 4;
        private readonly FixedTickClock _clock = new FixedTickClock(BattleInstance.FrameRate, Stopwatch.Frequency);
        private Action<FixedFrameContext> _onFixedTick;
        private long _lastTimestamp;
        private readonly BattleEventCursor _events = new();
        private readonly Action<ulong> _consumeEvents;

        internal ClientBattle()
        {
            _consumeEvents = ConsumeEvents;
            Input = new ClientBattleInput(this);
            FrameStateSync = new ClientBattleFrameStateSync(this);
            Prediction = new ClientBattlePrediction(this);
            Players = new ClientBattlePlayers(Prediction.LoseControl);
        }

        public Guid BattleId { get; private set; }
        public bool IsReplay => Replay != null;
        internal ClientBattleReplay Replay { get; private set; }
        public BattleInstance Battle { get; } = new BattleInstance();
        public ClientBattlePlayers Players { get; }
        public ClientBattleInput Input { get; }
        internal BattleInputController Controls { get; private set; }
        public ClientBattleTimeline Timeline { get; } = new ClientBattleTimeline();
        public ClientBattleNetworkStats NetworkStats => Timeline.NetworkStats;
        public ClientBattleFrameStateSync FrameStateSync { get; }
        public ClientBattlePrediction Prediction { get; }
        public BattlePresentation Presentation { get; } = new BattlePresentation();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private bool _predictionSmoothingEnabled = true;
        internal bool PredictionSmoothingEnabled
        {
            get => _predictionSmoothingEnabled;
            set
            {
                _predictionSmoothingEnabled = value;
                PredictedView?.SetSmoothing(value);
            }
        }

        internal ClientBattleTrafficStats Traffic { get; } = new();
        internal BattlePropertyCheck PropertyCheck { get; } = new();
        internal BattleMovementTrace MovementTrace { get; } = new BattleMovementTrace();
#endif
        public int FrameRate => _clock.FrameRate;
        public ulong CurrentFrameID => IsReplay ? (ulong)Replay.Step : Battle.CurrentFrameID;
        public long PendingFrames => Timeline.IsInitialized ? Prediction.PendingFrames : _clock.PendingFrames;
        public double InterpolationAlpha => IsReplay ? Replay.Alpha : Timeline.IsInitialized ? Prediction.InterpolationAlpha : _clock.InterpolationAlpha;

        /// <summary>初始化共享模拟和战斗表现，准备完成后开始累计本局时间。</summary>
        internal void Init(BattleInitData initData, Guid localAvatarId, NetworkClock clock, MobaInputSystem input, Action<FixedFrameContext> onFixedTick)
        {
            BattleId = initData.BattleId;
            try
            {
                Battle.Init(initData, Lane, BattleEntitySimulationMode.Proxy, Input);
                FrameStateSync.Init();
                Players.Init(localAvatarId, initData.Heroes);
                if (initData.Heroes.Count != 0)
                {
                    Timeline.Init(initData.BattleStartTimeUs, clock);
                }
                Players.TryGetLocalEntityId(out var localId);
                Presentation.Init(initData.Heroes, localId, Battle.GetSystem<BattleNavigationSystem>());
                if (localId.IsValid)
                {
                    Controls = new BattleInputController(this, input);
                }
                _onFixedTick = onFixedTick;
                _lastTimestamp = Stopwatch.GetTimestamp();
            }
            catch
            {
                UnInit();
                throw;
            }
        }

        internal void InitReplay(string path, BattleConfig config)
        {
            var map = LoadMap();
            // 使用本地地图和配置，从录像初态和输入序列预计算整局战斗。
            var file = BattleReplayFile.Open(path, config.Definitions, map);
            Replay = new ClientBattleReplay(file);
            BattleId = file.Init.BattleId;
            try
            {
                Replay.Init(this);
                _lastTimestamp = Stopwatch.GetTimestamp();
            }
            catch
            {
                UnInit();
                throw;
            }
        }

        private static BattleNavigationMap _lane;
        internal static BattleNavigationMap Lane => _lane ??= LoadMap();

        private static BattleNavigationMap LoadMap()
        {
            var handle = AssetModule.Instance.LoadAssetAsync<UnityEngine.TextAsset>("Moba/Asb/Map/Lane.bytes");
            try
            {
                var data = handle.WaitForCompletion<UnityEngine.TextAsset>();
                if (data == null)
                {
                    throw new InvalidDataException($"Cannot load navigation map. {handle.Error}");
                }
                using var stream = new MemoryStream(data.bytes, false);
                return BattleNavigationMap.Read(stream);
            }
            finally
            {
                handle.Release();
            }
        }

        /// <summary>联机先提交整批快照，再更新目标。没有预测步时仍推进输入确认和远端播放。</summary>
        internal void Update()
        {
            long now = Stopwatch.GetTimestamp();
            long elapsed = now - _lastTimestamp;
            _lastTimestamp = now;

            if (IsReplay)
            {
                Replay.Update(this, (double)elapsed / Stopwatch.Frequency);
                return;
            }

            if (Timeline.IsInitialized)
            {
                double deltaTime = (double)elapsed / Stopwatch.Frequency;
                Timeline.BeginUpdate(deltaTime, Input.LastSentCommandSeq);
                FrameStateSync.ApplyPending();
                Timeline.Advance(deltaTime, FrameStateSync);
                Controls?.Update();
                Input.UpdateMovement();
                PredictedView?.AdvanceCorrection((float)deltaTime);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Traffic.Update();
                MovementTrace.BeginUpdate();
#endif
                Prediction.Advance(MaxFramesPerUpdate);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                PropertyCheck.AfterPrediction(FrameStateSync);
#endif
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
                RenderPresentation();
            }
        }

        private void RenderPresentation()
        {
            ReadOnlySpan<BattleHeroState> from = default;
            ReadOnlySpan<BattleHeroState> next = default;
            BattleWorldState world = default, nextWorld = default;
            ulong id = Timeline.RenderFrameID;
            if (Timeline.IsInitialized && FrameStateSync.TryGetFrame(id, out var frame))
            {
                from = frame.Heroes;
                world = frame.World;
                if (FrameStateSync.TryGetFrame(id + 1, out var following))
                {
                    next = following.Heroes;
                    nextWorld = following.World;
                }
            }
            var args = new BattlePresentationRenderParams
            {
                FrameID = id,
                World = world,
                NextWorld = nextWorld,
                Heroes = from,
                NextHeroes = next,
                RenderAlpha = (float)Timeline.RenderAlpha,
                LocalAlpha = (float)InterpolationAlpha,
                PredictedSlot = Prediction.IsActive ? Prediction.LocalSlot : -1,
                PredictedPrevious = Prediction.PreviousState,
                PredictedCurrent = Prediction.CurrentState,
                PredictedSeconds = Prediction.RenderSeconds,
                Attack = Prediction.Attack,
                Input = Controls?.Abilities,
                Sync = FrameStateSync,
                PlaybackRate = 1
            };
            // 最新快照还原与摇杆重放结束后，使用本轮最终姿态刷新预览。
            args.Input?.Update();
            if (!from.IsEmpty && Presentation.Cues != null)
            {
                UpdateEvents(id);
            }
            Presentation.Render(args);
        }

        private void UpdateEvents(ulong id)
        {
            ulong oldest = FrameStateSync.OldestServerFrameID;
            ulong previous = _events.LastConsumedFrameID;
            if (_events.Align(oldest))
            {
                // 中途进入、非连续全量和历史覆盖只恢复基准。连续 Full 仍按正常进度播放。
                if (previous != 0)
                {
                    UnityEngine.Debug.LogWarning($"Battle {BattleId}: skipped events {previous + 1}..{oldest}.");
                }
                Presentation.Events.Clear();
                Presentation.Cues.Clear();
            }
            AdvanceEvents(id, Timeline.RenderAlpha);
        }

        internal void ResetEvents(ulong baseline)
        {
            Presentation.Events.Clear();
            Presentation.Cues.Clear();
            _events.Reset(baseline);
        }

        internal void AdvanceEvents(ulong frame, double alpha)
        {
            _events.Advance(frame, _consumeEvents);
            Presentation.Events.Update(frame, alpha);
        }

        private void ConsumeEvents(ulong frame)
        {
            BattleFrameState current, previous;
            if (IsReplay)
            {
                current = Replay.ReadState(frame);
                previous = Replay.ReadState(frame - 1);
            }
            else
            {
                if (!FrameStateSync.TryGetFrame(frame, out var sample))
                {
                    throw new InvalidOperationException($"Missing event frame {frame}.");
                }
                current = sample.State;
                previous = FrameStateSync.TryGetFrame(frame - 1, out var prior) ? prior.State : null;
            }
            Presentation.Events.Play(current);
            Presentation.Cues.Observe(current, previous);
        }

        private BattlePresentationHeroPrediction PredictedView =>
            Prediction.IsActive ? Presentation.Entities.HeroAt(Prediction.LocalSlot).Prediction : null;

        internal void OnPredictionChanged(BattleEntityId id, bool active)
        {
            var hero = Presentation.Entities.GetHero(id);
            hero.SetPredicted(active);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            hero.Prediction?.SetSmoothing(PredictionSmoothingEnabled);
#endif
        }

        internal void OnPredictionReset() => PredictedView.ResetCorrection();

        // 重放结束后立即比较同一时刻的两条路径，后续正向步会覆盖这对预测状态。
        internal void OnPredictionCorrected(in BattleHeroState oldPrevious, in BattleHeroState oldCurrent, float alpha)
        {
            float distance = PredictedView.OnPredictionCorrected(oldPrevious, oldCurrent,
                Prediction.PreviousState, Prediction.CurrentState, alpha);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            MovementTrace.RecordCorrection(distance);
#endif
        }

        // 正向推进才通知外部。回调若结束当前对局，不再补帧。
        internal bool AfterForwardStep(FixedFrameContext context)
        {
            _onFixedTick?.Invoke(context);
            return Battle.IsInitialized;
        }

        /// <summary>解除本局回调、视图和主控关系后释放共享系统。</summary>
        internal void UnInit()
        {
            _onFixedTick = null;
            Replay?.Dispose();
            Replay = null;
            _clock.Reset();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            MovementTrace.Clear();
            PropertyCheck.Cancel();
#endif
            Controls?.UnInit();
            Controls = null;
            _events.Reset(0);
            Prediction.UnInit();
            Presentation.UnInit();
            Timeline.UnInit();
            FrameStateSync.UnInit();
            Players.UnInit();
            BattleId = Guid.Empty;
            Battle.UnInit();
        }
    }
}
