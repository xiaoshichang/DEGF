using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>方向和路径共用定点积分逻辑，代理直接还原帧末状态。</summary>
    public sealed partial class BattleMovementComponent : BattleComponent
    {
        private BattleMovementState _state;

        public BattleMovementState State => _state;
        public ReadOnlySpan<FixedVector2> RemainingPath => _state.RemainingPath;
        public bool IsMoving => Locomotion == BattleLocomotionState.Run;

        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleLocomotionState Locomotion { get; private set; }

        // 路径及其积分只归模拟端。方向输入、移速和移动限制用于客户端预测与恢复。
        [BattleProperty(BattlePropertyFlag.Sync)]
        internal sbyte DirectionX { get => _state.DirectionX; private set => _state.DirectionX = value; }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal sbyte DirectionY { get => _state.DirectionY; private set => _state.DirectionY = value; }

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
        internal void RestoreDirection() => _state.RestoreDirection(DirectionX, DirectionY);

        /// <summary>出生时直接使用本单位的有效移速。</summary>
        protected override void OnInit()
        {
            _state.Speed = Owner.GetComponent<BattleAttributeComponent>().MoveSpeed.CurrentValue;
        }

        // 变速不重置方向、路径、积分余数或停步状态。
        internal void SetSpeed(FixedPoint speed) => _state.Speed = speed;

        internal void Stop() => _state.Stop();

        internal void SetDirection(sbyte x, sbyte y) => _state.SetDirection(x, y);

        internal void SetPath(FixedVector2 position, FixedVector2[] path, ulong frameID)
        {
            if (path.Length == 0)
            {
                Stop();
                return;
            }
            if (path.Length > BattleMovementCodec.MaxCorners)
            {
                return;
            }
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
                AdvancePath(transform, distance);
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

        private void AdvancePath(BattleTransformComponent transform, FixedPoint distance)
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
                if (_state.Traveled + distance < length)
                {
                    // 从段起点累计里程，避免每帧截断方向分量造成沿途偏移。
                    _state.Traveled += distance;
                    transform.SetPosition(FixedVector2.MoveTowards(origin, target, _state.Traveled));
                    return;
                }
                transform.SetPosition(target);
                distance -= length - _state.Traveled;
                ++_state.NextCorner;
                _state.Traveled = 0;
                if (_state.NextCorner == _state.Path.Length)
                {
                    _state.Stop();
                    return;
                }
            }
        }
    }
}
