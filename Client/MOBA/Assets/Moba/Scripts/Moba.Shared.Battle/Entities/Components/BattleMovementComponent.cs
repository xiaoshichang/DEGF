using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>方向和路径共用定点积分逻辑，代理直接还原帧末状态。</summary>
    public sealed class BattleMovementComponent : BattleComponent
    {
        private BattleMovementState _state;

        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleMovementState State => _state;
        public ReadOnlySpan<FixedVector2> RemainingPath => _state.RemainingPath;
        public bool IsMoving => _state.IsMoving;

        /// <summary>出生时直接使用本单位的有效移速。</summary>
        protected override void OnInit()
        {
            _state.Speed = Owner.GetComponent<BattleAttributeComponent>().Set.MoveSpeed.CurrentValue;
        }

        // 属性提交统一标记实体。变速不重置方向、路径、积分余数或停步状态。
        internal void SetSpeed(FixedPoint speed) => _state.Speed = speed;

        // 还原不触发换路，也不清除段进度和积分余数。
        internal void RestoreState(in BattleMovementState state) => _state = state;

        internal void Stop(ulong frameID)
        {
            _state.Stop();
            Owner.ChangedFrameID = frameID;
        }

        internal void SetDirection(sbyte x, sbyte y, ulong frameID)
        {
            _state.SetDirection(x, y);
            Owner.ChangedFrameID = frameID;
        }

        internal void SetPath(FixedVector2 position, FixedVector2[] path, ulong frameID)
        {
            if (path.Length == 0)
            {
                Stop(frameID);
                return;
            }
            if (path.Length > BattleMovementCodec.MaxCorners)
            {
                return;
            }
            // 同一英雄同一帧的多次改点只发布最后一条路径。
            _state.SetPath(frameID, position, path);
            Owner.ChangedFrameID = frameID;
        }

        internal void Advance(BattleTransformComponent transform, BattleNavigationSystem navigation, FixedPoint radius, ulong frameID)
        {
            var total = _state.Speed + _state.Remainder;
            var distance = total / BattleInstance.FrameRate;
            _state.Remainder = total - distance * BattleInstance.FrameRate;
            Owner.ChangedFrameID = frameID;

            if (_state.Mode == BattleMovementMode.Direction)
            {
                AdvanceDirection(transform, navigation, radius, distance);
                return;
            }
            AdvancePath(transform, distance);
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
