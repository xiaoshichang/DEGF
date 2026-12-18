using System;
using FixedNumerics;

namespace Moba.Battle
{
    public enum BattleMovementMode : byte
    {
        Idle = 0,
        Direction = 1,
        Path = 2
    }

    /// <summary>可续算的移动状态。路径建立后只读，跨拐点只改变游标，历史和模拟可以安全共享数组。</summary>
    public struct BattleMovementState
    {
        private FixedVector2[] _corners;

        public BattleMovementMode Mode { get; private set; }
        public sbyte DirectionX { get; private set; }
        public sbyte DirectionY { get; private set; }
        internal FixedVector2 UnitDirection { get; private set; }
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
        public bool IsMoving => !IsBlocked && Speed > 0 && Mode != BattleMovementMode.Idle;

        // 切换模式时整体丢弃旧方向和路径。连续转向或换路保留积分余数，停止才清零。
        private void ResetMode(BattleMovementMode mode)
        {
            this = new BattleMovementState
            {
                Mode = mode,
                Speed = Speed,
                IsBlocked = IsBlocked,
                Remainder = mode == BattleMovementMode.Idle ? 0 : Remainder
            };
        }

        internal void Stop() => ResetMode(BattleMovementMode.Idle);

        internal void SetDirection(sbyte x, sbyte y)
        {
            // 路径模式的方向字段也是零，必须先清除路径和积分余数再判断方向重复。
            if (x == 0 && y == 0)
            {
                Stop();
                return;
            }
            if (DirectionX == x && DirectionY == y)
            {
                return;
            }
            ResetMode(BattleMovementMode.Direction);
            DirectionX = x;
            DirectionY = y;
            // 等比缩小到百分位，保留所有输入精度，同时让归一化的中间平方落在 Int64 内。
            UnitDirection = new FixedVector2(FixedPoint.FromRatio(x, 100), FixedPoint.FromRatio(y, 100)).Normalized;
        }

        // 接管寻路或解码产生的新数组，之后只允许整体替换。
        internal void SetPath(ulong pathID, FixedVector2 start, FixedVector2[] corners)
        {
            ResetMode(BattleMovementMode.Path);
            PathID = pathID;
            PathStart = start;
            _corners = corners;
        }
    }
}
