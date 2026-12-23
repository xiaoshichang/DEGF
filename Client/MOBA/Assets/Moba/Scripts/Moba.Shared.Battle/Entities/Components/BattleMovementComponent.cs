using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>方向和路径共用定点积分逻辑，代理直接还原帧末状态。</summary>
    public sealed partial class BattleMovementComponent : BattleComponent
    {
        private BattleMovementState _state;
        internal BattleChaseState Chase;
        public BattleChaseFailure LastChaseFailure { get; internal set; }

        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleMovementControl Control { get; private set; }

        public BattleMovementState State => _state;
        public ReadOnlySpan<FixedVector2> RemainingPath => _state.RemainingPath;
        public bool IsMoving => Locomotion == BattleLocomotionState.Run;

        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleLocomotionState Locomotion { get; private set; }

        // 路径及其积分只归模拟端。手动方向由意图组件同步。
        [BattleProperty(BattlePropertyFlag.Sync)]
        internal bool IsBlocked { get => _state.IsBlocked; private set => _state.IsBlocked = value; }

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
            if (Control == BattleMovementControl.Manual) _state.RestoreDirection(move.DirectionX, move.DirectionY);
            else _state.Stop();
        }

        /// <summary>出生时直接使用本单位的有效移速。</summary>
        protected override void OnInit()
        {
            _state.Speed = Owner.GetComponent<BattleAttributeComponent>().MoveSpeed.CurrentValue;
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
            if (Control == BattleMovementControl.Chase) Stop();
            Control = BattleMovementControl.Manual;
            _state.SetDirection(move.DirectionX, move.DirectionY);
        }

        public FixedPoint RepathElapsed => Chase.RepathElapsed;

        internal void SetChasePath(FixedVector2 position, FixedVector2[] path, ulong frameID)
        {
            Control = BattleMovementControl.Chase;
            _state.SetPath(frameID, position, path);
        }

        internal void Advance(BattleTransformComponent transform, BattleNavigationSystem navigation, FixedPoint radius)
        {
            if (!_state.CanAdvance)
            {
                Locomotion = BattleLocomotionState.Idle;
                return;
            }

            var start = transform.Position;
            var total = _state.Speed + _state.Remainder;
            var distance = total / BattleInstance.FrameRate;
            _state.Remainder = total - distance * BattleInstance.FrameRate;

            if (_state.Mode == BattleMovementMode.Direction)
            {
                AdvanceDirection(transform, navigation, radius, distance);
            }
            else
            {
                AdvancePath(transform, distance, navigation, radius);
            }
            // 只统计主动移动造成的位移。顶墙保持待机，抵达终点的最后一步仍有跑步动作。
            Locomotion = transform.Position == start ? BattleLocomotionState.Idle : BattleLocomotionState.Run;
        }

        private void AdvanceDirection(BattleTransformComponent transform, BattleNavigationSystem navigation, FixedPoint radius, FixedPoint distance)
        {
            // 朝向只跟随输入。墙面限制实际位移，原地顶墙时仍允许转身。
            transform.Direction = _state.UnitDirection;
            var start = transform.Position;
            var end = navigation.MoveAndSlide(start, _state.UnitDirection * distance, radius);
            if (end != start)
            {
                transform.SetPosition(end);
            }
        }

        private void AdvancePath(BattleTransformComponent transform, FixedPoint distance, BattleNavigationSystem navigation, FixedPoint radius)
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
                    if (BattleTargetRules.IsWithinRange(end, Chase.TargetPosition, Chase.LastCastRange)) Stop();
                    return;
                }
            }
        }
    }
}
