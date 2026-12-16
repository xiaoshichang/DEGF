using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>定点逻辑姿态。修改位置时同步移动碰撞体，表现插值不回写。</summary>
    public sealed class BattleTransformComponent : BattleComponent
    {
        [BattleProperty(BattlePropertyFlag.Sync)]
        public FixedVector2 Position { get; private set; }

        [BattleProperty(BattlePropertyFlag.Sync)]
        public FixedVector2 Direction { get; set; }

        internal BattleTransformComponent(FixedVector2 position, FixedVector2 direction)
        {
            Position = position;
            Direction = direction;
        }

        internal event Action<FixedVector2> PositionChanging;

        public void SetPosition(FixedVector2 position)
        {
            PositionChanging?.Invoke(position);
            Position = position;
        }
    }
}
