using System;
using FixedTick;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>从最新权威帧恢复本人，重放未确认输入，再按预测时间轴向前推进。</summary>
    public sealed class ClientBattlePrediction
    {
        private const int MaxResimulationFrames = 32;
        private readonly ClientBattle _owner;
        private BattleHero _hero;
        private ulong _lastReconciledServerFrameID;
        private ulong _lastNotifiedFrameID;

        internal ClientBattlePrediction(ClientBattle owner) => _owner = owner;

        public ClientBasicAttackPrediction Attack { get; private set; }
        public bool Enabled { get; internal set; } = true;
        public bool IsActive => _hero != null;
        public long PendingFrames => IsActive && _owner.Timeline.PredictionFrameID > _owner.CurrentFrameID
            ? (long)(_owner.Timeline.PredictionFrameID - _owner.CurrentFrameID) : 0;
        internal int LocalSlot => _hero.Seat.SeatId - 1;
        public BattleHeroState PreviousState { get; private set; }
        public BattleHeroState CurrentState { get; private set; }
        public double InterpolationAlpha { get; private set; }

        // 刚恢复基准时两个端点相同。推进后按实际完成的相邻预测步采样，不能使用尚未追上的目标时间。
        internal double RenderSeconds
        {
            get
            {
                double frame = _owner.CurrentFrameID;
                if (_owner.CurrentFrameID > _lastReconciledServerFrameID)
                {
                    frame = frame - 1 + InterpolationAlpha;
                }
                return frame / BattleInstance.FrameRate;
            }
        }

        /// <summary>本轮快照和确认已按序提交。只从最新基准恢复一次，重模拟不占用正向补帧预算。</summary>
        internal void Advance(int maxFrames)
        {
            var timeline = _owner.Timeline;
            var sync = _owner.FrameStateSync;
            if ((!Enabled && !IsActive) || !sync.TryGetFrame(sync.LastAppliedServerFrameID, out var latest))
            {
                return;
            }
            if (!Enabled || !timeline.IsPredictionReady || sync.IsStopped || !_owner.Players.TryGetLocalEntityId(out var id)
                || (IsActive && _hero.Id != id))
            {
                if (IsActive)
                {
                    // 即使本轮没有新快照，也要让本人逻辑位置和碰撞体回到最近权威状态。
                    Stop();
                    _owner.OnPredictionReset();
                    _owner.Battle.ApplyProxyState(latest.State);
                }
                return;
            }

            if (!IsActive)
            {
                Start(id, latest);
            }
            else if (latest.ServerFrameID > _lastReconciledServerFrameID)
            {
                Reconcile(latest);
            }

            ulong target = timeline.PredictionFrameID;
            for (int i = 0; i < maxFrames && _owner.CurrentFrameID < target; ++i)
            {
                var context = new FixedFrameContext(_owner.CurrentFrameID + 1, BattleInstance.FrameRate);
                SimulateFrame(context);
                InterpolationAlpha = 0;
                // 超限回退或重新接管后，正向追赶也可能经过已通知的帧。旧帧不能再次回调或采样本地绑定。
                if (context.FrameID <= _lastNotifiedFrameID)
                {
                    continue;
                }
                _lastNotifiedFrameID = context.FrameID;
                if (!_owner.AfterForwardStep(context))
                {
                    return;
                }
            }

            InterpolationAlpha = GetInterpolationAlpha();
        }

        // 落后时最新可采样时刻是当前帧末。校时或 RTT 减小导致目标回退时，保持已显示进度直到目标追上。
        private double GetInterpolationAlpha()
        {
            var timeline = _owner.Timeline;
            if (_owner.CurrentFrameID < timeline.PredictionFrameID)
            {
                return 1;
            }
            return _owner.CurrentFrameID == timeline.PredictionFrameID
                ? Math.Max(InterpolationAlpha, timeline.PredictionAlpha)
                : InterpolationAlpha;
        }

        /// <summary>首次或重新接管本人时直接从最新权威帧起步，不沿用上一次预测的模拟进度。</summary>
        private void Start(BattleEntityId id, in AuthoritativeFrameInfo frame)
        {
            var battle = _owner.Battle;
            _hero = (BattleHero)battle.GetSystem<BattleEntitySystem>().GetEntity(id);
            _hero.SetPredicted(true);
            Attack = new ClientBasicAttackPrediction(_hero);
            _owner.OnPredictionReset();
            Restore(frame);
        }

        // 状态和输入消费进度必须来自同一帧末。两端先取基准，首步后自然成为相邻的两个状态。
        private void Restore(in AuthoritativeFrameInfo frame)
        {
            Attack.Restore();
            _owner.Battle.RestoreFrame(frame.State);
            _owner.Input.RestorePrediction(frame.LastProcessedCommandSeq);
            PreviousState = CurrentState = _hero.CaptureState();
            _lastReconciledServerFrameID = frame.ServerFrameID;
        }

        private void Reconcile(in AuthoritativeFrameInfo frame)
        {
            ulong previousFrameID = _owner.CurrentFrameID;
            var oldPrevious = PreviousState;
            var oldCurrent = CurrentState;
            bool historyReset = _lastReconciledServerFrameID < _owner.FrameStateSync.OldestServerFrameID;
            Restore(frame);

            // 基准已领先或跨度过大时，放弃旧进度，从新基准按正常预算追赶。未确认输入仍在原队列。
            if (frame.ServerFrameID > previousFrameID || previousFrameID - frame.ServerFrameID > MaxResimulationFrames)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                _owner.MovementTrace.RecordRebase();
#endif
                _owner.OnPredictionReset();
                InterpolationAlpha = 0;
                return;
            }

            // 回到同一预测帧，只替换插值端点，保留本轮开始时的插值进度。
            while (_owner.CurrentFrameID < previousFrameID)
            {
                SimulateFrame(new FixedFrameContext(_owner.CurrentFrameID + 1, BattleInstance.FrameRate));
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _owner.MovementTrace.RecordReplay((int)(previousFrameID - frame.ServerFrameID));
#endif

            if (historyReset)
            {
                _owner.OnPredictionReset();
                return;
            }

            // 在正向推进之前比较。基准已到原预测帧时，重建后只有该帧末可以与旧结果对齐。
            float alpha = frame.ServerFrameID == previousFrameID ? 1f : (float)GetInterpolationAlpha();
            _owner.OnPredictionCorrected(oldPrevious, oldCurrent, alpha);
        }

        // 单步只执行输入、共享模拟和状态采集。发包、外部回调和渲染均留在单步之外。
        private void SimulateFrame(FixedFrameContext context)
        {
            _owner.Battle.FixedTick(context);
            PreviousState = CurrentState;
            CurrentState = _hero.CaptureState();
        }

        internal void LoseControl()
        {
            _owner.Controls?.Cancel();
            _owner.Input.ClearPending();
            if (!IsActive)
            {
                return;
            }
            Stop();
            _owner.OnPredictionReset();
            var sync = _owner.FrameStateSync;
            if (sync.TryGetFrame(sync.LastAppliedServerFrameID, out var latest))
            {
                _owner.Battle.ApplyProxyState(latest.State);
            }
        }

        private void Stop()
        {
            Attack.Clear();
            Attack = null;
            _hero.SetPredicted(false);
            _hero = null;
            _lastReconciledServerFrameID = 0;
            PreviousState = CurrentState = default;
            InterpolationAlpha = 0;
        }

        /// <summary>在销毁共享实体之前释放本人预测绑定和相邻状态。</summary>
        internal void UnInit()
        {
            if (IsActive)
            {
                Stop();
            }
            _lastNotifiedFrameID = 0;
            Enabled = false;
        }
    }
}
