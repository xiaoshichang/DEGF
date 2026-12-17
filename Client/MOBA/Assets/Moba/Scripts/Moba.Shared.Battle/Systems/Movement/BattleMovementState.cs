using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>可续算的移动状态。路径建立后只读，跨拐点只改变游标，历史和模拟可以安全共享数组。</summary>
    public struct BattleMovementState
    {
        private FixedVector2[] _corners;

        public ulong PathID { get; private set; }
        public FixedVector2 PathStart { get; private set; }
        public ReadOnlySpan<FixedVector2> Path => _corners;
        public int NextCorner { get; internal set; }
        public FixedVector2 SegmentOrigin => NextCorner == 0 ? PathStart : _corners[NextCorner - 1];
        public ReadOnlySpan<FixedVector2> RemainingPath => _corners.AsSpan(NextCorner);
        public FixedPoint Traveled { get; internal set; }
        public FixedPoint Remainder { get; internal set; }
        public FixedPoint Speed { get; internal set; }
        public bool IsBlocked { get; internal set; }
        public bool IsMoving => !IsBlocked && Speed > 0 && !RemainingPath.IsEmpty;

        // 接管寻路或解码产生的新数组，之后只允许整体替换。
        internal void SetPath(ulong pathID, FixedVector2 start, FixedVector2[] corners)
        {
            PathID = pathID;
            PathStart = start;
            _corners = corners;
            NextCorner = 0;
            Traveled = 0;
        }
    }
}
