using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>一个英雄的帧末值。按组件组合逻辑状态，不持有实体、碰撞句柄或表现对象。</summary>
    public readonly struct BattleHeroState
    {
        public FixedVector2 Position { get; }
        public FixedVector2 Direction { get; }
        public FixedPoint CollisionRadius { get; }
        public BattleMovementState Movement { get; }
        public ReadOnlySpan<FixedVector2> RemainingPath => Movement.RemainingPath;
        public bool IsMoving => Movement.IsMoving;

        internal BattleHeroState(FixedVector2 position, FixedVector2 direction, FixedPoint collisionRadius, in BattleMovementState movement)
        {
            Position = position;
            Direction = direction;
            CollisionRadius = collisionRadius;
            Movement = movement;
        }
    }
}
