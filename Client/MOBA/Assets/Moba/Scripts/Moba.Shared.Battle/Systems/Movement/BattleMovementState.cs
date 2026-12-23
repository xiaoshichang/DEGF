using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>本步主动移动的结果，供预测和代理播放相同的动作。</summary>
    public enum BattleLocomotionState : byte
    {
        Idle = 0,
        Run = 1
    }

    public enum BattleMovementMode : byte
    {
        Idle = 0,
        Direction = 1,
        Path = 2
    }

    /// <summary>模拟端的移动状态。路径建立后只读，跨拐点只改变游标，路径数据不进入快照。</summary>
    public struct BattleMovementState
    {
        private FixedVector2[] _corners;

        public BattleMovementMode Mode { get; private set; }
        public sbyte DirectionX { get; internal set; }
        public sbyte DirectionY { get; internal set; }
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
        internal bool CanAdvance => !IsBlocked && Speed > 0 && Mode != BattleMovementMode.Idle;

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
            // 松开摇杆只结束方向移动，不能中断路径。快照恢复仍按权威方向重建状态。
            if (x == 0 && y == 0 && Mode != BattleMovementMode.Direction)
            {
                return;
            }
            if (Mode == BattleMovementMode.Direction && DirectionX == x && DirectionY == y)
            {
                return;
            }
            RestoreDirection(x, y);
        }

        internal void RestoreDirection(sbyte x, sbyte y)
        {
            if (x == 0 && y == 0)
            {
                Stop();
                return;
            }
            ResetMode(BattleMovementMode.Direction);
            DirectionX = x;
            DirectionY = y;
            // 等比缩小到百分位，保留所有输入精度，同时让归一化的中间平方落在 Int64 内。
            UnitDirection = new FixedVector2(FixedPoint.FromRatio(x, 100), FixedPoint.FromRatio(y, 100)).Normalized;
        }

        // 接管寻路产生的新数组，之后只允许整体替换。
        internal void SetPath(ulong pathID, FixedVector2 start, FixedVector2[] corners)
        {
            ResetMode(BattleMovementMode.Path);
            PathID = pathID;
            PathStart = start;
            _corners = corners;
        }
    }
}
