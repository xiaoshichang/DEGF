using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>路径不含起点。权威和预测使用同一份定点积分逻辑，代理直接还原帧末状态。</summary>
    public sealed class BattleMovementComponent : BattleComponent
    {
        private BattleMovementState _state;

        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleMovementState State => _state;
        public ReadOnlySpan<FixedVector2> RemainingPath => _state.RemainingPath;
        public bool IsMoving => _state.IsMoving;

        protected override void OnInit()
        {
            _state.Speed = BattleMovementSystem.DefaultSpeed;
            _state.SetPath(0, Owner.GetComponent<BattleTransformComponent>().Position, Array.Empty<FixedVector2>());
        }

        // 还原不触发换路，也不清除段进度和积分余数。
        internal void RestoreState(in BattleMovementState state) => _state = state;

        internal void SetPath(FixedVector2 position, FixedVector2[] path, ulong frameID)
        {
            if (!IsMoving || path.Length == 0)
            {
                _state.Remainder = 0;
            }
            // 同一英雄同一帧的多次改点只发布最后一条路径。
            _state.SetPath(frameID, position, path);
            Owner.ChangedFrameID = frameID;
        }

        internal void Advance(BattleTransformComponent transform, ulong frameID)
        {
            var total = _state.Speed + _state.Remainder;
            var distance = total / BattleInstance.FrameRate;
            _state.Remainder = total - distance * BattleInstance.FrameRate;
            Owner.ChangedFrameID = frameID;

            while (distance > 0 && IsMoving)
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
            }
        }
    }
}
