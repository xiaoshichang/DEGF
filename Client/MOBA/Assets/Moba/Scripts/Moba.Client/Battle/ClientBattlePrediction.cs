using System;
using FixedTick;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>组织本人的正向预测。时间轴给出目标，BattleInstance.CurrentFrameID 记录实际完成的逻辑帧。</summary>
    public sealed class ClientBattlePrediction
    {
        private readonly ClientBattle _owner;
        private BattleHero _hero;
        private Action<FixedFrameContext, BattleEntityId, BattleInput> _commandHandler;

        internal ClientBattlePrediction(ClientBattle owner) => _owner = owner;

        // 权威恢复与重放接入前只供开发调试，开关按局生效。
        public bool Enabled { get; internal set; }
        public bool IsActive => _hero != null;
        public long PendingFrames => IsActive && _owner.Timeline.PredictionFrameID > _owner.CurrentFrameID
            ? (long)(_owner.Timeline.PredictionFrameID - _owner.CurrentFrameID) : 0;
        internal int LocalSlot => _hero.Seat.SeatId - 1;
        public BattleHeroState PreviousState { get; private set; }
        public BattleHeroState CurrentState { get; private set; }
        public double InterpolationAlpha { get; private set; }

        /// <summary>每轮只检查一次预测条件。普通快照只更新代理，持续预测期间不反复恢复本人。</summary>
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
                    _owner.Battle.ApplyProxyState(latest.State);
                }
                return;
            }

            if (!IsActive)
            {
                Start(id, latest.State);
            }

            ulong target = timeline.PredictionFrameID;
            for (int i = 0; i < maxFrames && _owner.CurrentFrameID < target; ++i)
            {
                var context = new FixedFrameContext(_owner.CurrentFrameID + 1, BattleInstance.FrameRate);
                SimulateFrame(context);
                InterpolationAlpha = 0;
                if (!_owner.AfterForwardStep(context))
                {
                    return;
                }
            }

            // 落后时只显示最后算完的姿态。校时或 RTT 减小导致目标回退时，保持已显示进度直到目标追上。
            if (_owner.CurrentFrameID < target)
            {
                InterpolationAlpha = 1;
            }
            else if (_owner.CurrentFrameID == target)
            {
                InterpolationAlpha = Math.Max(InterpolationAlpha, timeline.PredictionAlpha);
            }
        }

        /// <summary>从最新权威帧末接管本人。首步沿用原路径和积分进度，初始插值两端取同一份值。</summary>
        private void Start(BattleEntityId id, BattleFrameState state)
        {
            var battle = _owner.Battle;
            _hero = (BattleHero)battle.GetSystem<BattleEntitySystem>().GetEntity(id);
            _commandHandler = battle.GetSystem<BattleMovementSystem>().ProcessCommand;
            _hero.SetPredicted(true);
            battle.RestoreFrame(state);
            PreviousState = CurrentState = _hero.CaptureState();
        }

        // 单步只执行输入、共享模拟和状态采集。发包、外部回调和渲染均留在单步之外。
        private void SimulateFrame(FixedFrameContext context)
        {
            _owner.Input.PredictInputs(context, _hero.Id, _commandHandler);
            _owner.Battle.FixedTick(context);
            PreviousState = CurrentState;
            CurrentState = _hero.CaptureState();
        }

        private void Stop()
        {
            _hero.SetPredicted(false);
            _hero = null;
            _commandHandler = null;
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
            Enabled = false;
        }
    }
}
