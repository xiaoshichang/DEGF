using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>逻辑路径不包含起点。跨拐点沿用本帧剩余预算，换路时从当前权威位置重新开始。</summary>
    public sealed class BattleMovementComponent : BattleComponent
    {
        private FixedVector2[] _path = Array.Empty<FixedVector2>();
        private int _next;
        private FixedVector2 _origin;
        private FixedPoint _traveled;
        private FixedPoint _remainder;

        [BattleProperty(BattlePropertyFlag.Sync)]
        public ReadOnlySpan<FixedVector2> RemainingPath => _path.AsSpan(_next);
        public bool IsMoving => _next < _path.Length;
        internal ulong PathChangedFrameID { get; private set; }
        internal ulong PositionChangedFrameID { get; private set; }

        internal void SetPath(FixedVector2 position, FixedVector2[] path, ulong frameID)
        {
            if (!IsMoving)
            {
                _remainder = 0;
            }
            _path = path;
            _next = 0;
            _origin = position;
            _traveled = 0;
            PathChangedFrameID = frameID;
        }

        internal void Advance(BattleTransformComponent transform, FixedPoint speed, ulong frameID)
        {
            var total = speed + _remainder;
            var distance = total / BattleInstance.FrameRate;
            _remainder = total - distance * BattleInstance.FrameRate;
            PositionChangedFrameID = frameID;

            while (distance > 0 && IsMoving)
            {
                var target = _path[_next];
                var segment = target - _origin;
                FixedPoint length = segment.Length;
                if (length > 0)
                {
                    transform.Direction = segment.Normalized;
                }
                if (_traveled + distance < length)
                {
                    // 从段起点累计里程，避免每帧截断方向分量造成沿途偏移。
                    _traveled += distance;
                    transform.SetPosition(FixedVector2.MoveTowards(_origin, target, _traveled));
                    return;
                }
                transform.SetPosition(target);
                distance -= length - _traveled;
                ++_next;
                _origin = target;
                _traveled = 0;
                PathChangedFrameID = frameID;
            }
        }
    }
}
