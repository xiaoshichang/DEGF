using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>方向和路径共用定点积分逻辑，代理直接还原帧末状态。</summary>
    public sealed partial class BattleEntityMovementComponent : BattleEntityComponent
    {
        private BattleMovementState _state;
        internal BattleChaseState Chase;
        public BattleChaseFailure LastChaseFailure { get; internal set; }

        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleMovementControl Control { get; private set; }

        // 本人未确认的起手只暂停本地积分，不改变同步的移动限制和摇杆。
        internal bool PreviewPaused { get; set; }

        public BattleMovementState State => _state;
        public ReadOnlySpan<FixedVector2> RemainingPath => _state.RemainingPath;

        // 代理以及没有权威路径的预测追击都沿用快照中的位置和动画。
        internal bool ShouldSimulate => Owner.IsSimulated
            && !(Owner.SimulationMode == BattleEntitySimulationMode.Prediction && Control == BattleMovementControl.Chase);

        // 路径及其积分只归模拟端。手动方向由意图组件同步。
        [BattleProperty(BattlePropertyFlag.Sync)]
        internal bool IsBlocked { get => _state.IsBlocked; set => _state.IsBlocked = value; }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint Remainder
        {
            get => _state.Mode == BattleMovementMode.Direction ? _state.Remainder : 0;
            private set => _state.Remainder = value;
        }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint Speed { get => _state.Speed; private set => _state.Speed = value; }

        // 所有同步字段写回后再一次性重建方向，避免中间的零向量清除有效余数。
        internal void RestoreControl(in BattleMoveIntent move)
        {
            if (Control == BattleMovementControl.Manual)
            {
                _state.RestoreDirection(move.DirectionX, move.DirectionY);
            }
            else
            {
                _state.Stop();
            }
        }

        /// <summary>出生时直接使用本单位的有效移速。</summary>
        protected override void OnInit()
        {
            _state.Speed = Owner.GetComponent<BattleEntityAttributeComponent>().MoveSpeed.CurrentValue;
        }

        // 变速不重置方向、路径、积分余数或停步状态。
        internal void SetSpeed(FixedPoint speed) => _state.Speed = speed;

        internal void Stop()
        {
            Control = BattleMovementControl.None;
            Chase = default;
            _state.Stop();
        }

        internal void SetManualDirection(in BattleMoveIntent move)
        {
            // 路径积分余数仅权威端持有，切换到摇杆时双端从相同的零余数起步。
            if (Control == BattleMovementControl.Chase)
            {
                Stop();
            }
            Control = BattleMovementControl.Manual;
            _state.SetDirection(move.DirectionX, move.DirectionY);
        }

        public FixedPoint RepathElapsed => Chase.RepathElapsed;

        internal void SetChasePath(FixedVector2 position, FixedVector2[] path, ulong frameID)
        {
            Control = BattleMovementControl.Chase;
            _state.SetPath(frameID, position, path);
        }

        internal FixedVector2 StepStart { get; private set; }

        internal void Advance(BattleEntityTransformComponent transform, BattleNavigationSystem navigation, FixedPoint radius)
        {
            StepStart = transform.Position;
            var unit = (BattleUnit)Owner;
            bool fleeing = unit.Controls.TryFear(out var origin);
            bool charmed = unit.Controls.Charmed && Control == BattleMovementControl.Chase && !_state.RemainingPath.IsEmpty;
            if (PreviewPaused || !_state.CanAdvance && !fleeing && !charmed)
            {
                return;
            }

            var speed = charmed ? _state.Speed * FixedPoint.FromRatio(3, 5) : _state.Speed;
            var total = speed + _state.Remainder;
            var distance = total / BattleInstance.FrameRate;
            _state.Remainder = total - distance * BattleInstance.FrameRate;

            if (fleeing)
            {
                if (!FixedVector2.TryNormalize(StepStart - origin, out var away))
                {
                    away = transform.Direction;
                }
                transform.Direction = away;
                transform.SetPosition(navigation.MoveAndSlide(StepStart, away * distance, radius));
            }
            else if (_state.Mode == BattleMovementMode.Direction)
            {
                AdvanceDirection(transform, navigation, radius, distance);
            }
            else
            {
                AdvancePath(transform, distance, navigation, radius);
            }
        }

        private void AdvanceDirection(BattleEntityTransformComponent transform, BattleNavigationSystem navigation, FixedPoint radius, FixedPoint distance)
        {
            // 按住技能锁定朝向，其余时候跟随输入，原地顶墙也允许转身。
            var unit = (BattleUnit)Owner;
            var action = unit.Action.Current;
            bool facingLocked = action.ActionSequence != 0 && action.Phase is AbilityPhase.Windup or AbilityPhase.Holding &&
                unit.Abilities[action.Slot].Ability.InputTrigger == AbilityInputTrigger.Hold;
            if (!facingLocked)
            {
                transform.Direction = _state.UnitDirection;
            }
            var start = transform.Position;
            var end = navigation.MoveAndSlide(start, _state.UnitDirection * distance, radius);
            if (end != start)
            {
                transform.SetPosition(end);
            }
        }

        private void AdvancePath(BattleEntityTransformComponent transform, FixedPoint distance, BattleNavigationSystem navigation, FixedPoint radius)
        {
            while (distance > 0)
            {
                var origin = _state.SegmentOrigin;
                var target = _state.Path[_state.NextCorner];
                var segment = target - origin;
                FixedPoint length = segment.Length;
                if (length > 0)
                {
                    transform.Direction = segment.Normalized;
                }
                var traveled = _state.Traveled + distance;
                var end = traveled < length ? FixedVector2.MoveTowards(origin, target, traveled) : target;
                // 路径段已校验。沿斜边插值可能偏到墙内一个刻度，按角色本步位置选择合法邻点。
                if (traveled < length)
                {
                    end = navigation.Query(radius).Snap(new NavPoint(transform.Position), new NavPoint(end)).Position;
                }
                // 目标尚未达到重规划阈值也可能已靠近，本步逐段截停，不能穿过整个射程圆。
                if (Chase.TargetPosition != Chase.LastTargetPosition
                    && BattleChase.TryEnterRange(transform.Position, end, Chase.TargetPosition, Chase.LastCastRange, out var stop)
                    && navigation.CanMove(transform.Position, stop, radius))
                {
                    transform.SetPosition(stop);
                    Stop();
                    return;
                }
                transform.SetPosition(end);
                if (traveled < length)
                {
                    // 从段起点累计里程，避免每帧截断方向分量造成沿途偏移。
                    _state.Traveled = traveled;
                    return;
                }
                distance -= length - _state.Traveled;
                ++_state.NextCorner;
                _state.Traveled = 0;
                if (_state.NextCorner == _state.Path.Length)
                {
                    // 目标已远离旧终点时保持追击控制权，下一步立即换路。
                    if (BattleTargetRules.IsWithinRange(end, Chase.TargetPosition, Chase.LastCastRange))
                    {
                        Stop();
                    }
                    return;
                }
            }
        }
    }
}
