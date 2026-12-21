using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>一个英雄的帧末值。按组件组合逻辑状态，不持有实体、碰撞句柄或表现对象。</summary>
    public readonly struct BattleHeroState
    {
        public FixedVector2 Position { get; }
        public FixedVector2 Direction { get; }
        public FixedPoint CollisionRadius => Attributes.CollisionRadius;
        public BattleAttributeValues Attributes { get; }
        public int Health => Attributes.Health;
        public int Mana => Attributes.Mana;
        public BattleMovementState Movement { get; }
        public ReadOnlySpan<FixedVector2> RemainingPath => Movement.RemainingPath;
        public bool IsMoving => Movement.IsMoving;

        internal BattleHeroState(FixedVector2 position, FixedVector2 direction, in BattleMovementState movement,
            in BattleAttributeValues attributes)
        {
            Position = position;
            Direction = direction;
            Attributes = attributes;
            Movement = movement;
        }
    }
}
