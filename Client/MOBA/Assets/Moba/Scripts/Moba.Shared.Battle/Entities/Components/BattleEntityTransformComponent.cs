using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>定点逻辑姿态。修改位置时同步移动碰撞体，表现插值不回写。</summary>
    public sealed partial class BattleEntityTransformComponent : BattleEntityComponent
    {
        private FixedVector2 _position;

        [BattleProperty(BattlePropertyFlag.Sync)]
        public FixedVector2 Position
        {
            get => _position;
            private set
            {
                if (_position != value)
                {
                    SetPosition(value);
                }
            }
        }

        [BattleProperty(BattlePropertyFlag.Sync)]
        public FixedVector2 Direction { get; set; }

        internal BattleEntityTransformComponent(FixedVector2 position, FixedVector2 direction)
        {
            _position = position;
            Direction = direction;
        }

        internal event Action<FixedVector2> PositionChanging;

        public void SetPosition(FixedVector2 position)
        {
            PositionChanging?.Invoke(position);
            _position = position;
        }
    }
}
