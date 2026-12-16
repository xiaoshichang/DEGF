using System;

namespace Moba.Battle
{
    /// <summary>局内实体的身份占位。英雄、小兵和建筑都使用同一种局内 ID。</summary>
    public class BattleEntity
    {
        public BattleEntity(BattleEntityId id)
        {
            if (!id.IsValid)
            {
                throw new ArgumentOutOfRangeException(nameof(id));
            }
            Id = id;
        }

        public BattleEntityId Id { get; }
    }
}
