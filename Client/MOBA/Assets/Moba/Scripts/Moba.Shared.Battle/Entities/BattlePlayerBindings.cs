using System;
using System.Collections.Generic;

namespace Moba.Battle
{
    /// <summary>单局玩家和主控单位的一对一关系。只保存身份，不持有局外或局内实体。</summary>
    public sealed class BattlePlayerBindings
    {
        private readonly Dictionary<Guid, BattleEntityId> _entities = new Dictionary<Guid, BattleEntityId>();
        private readonly Dictionary<BattleEntityId, Guid> _avatars = new Dictionary<BattleEntityId, Guid>();

        public int Count => _entities.Count;

        public void Bind(Guid avatarId, BattleEntityId entityId)
        {
            if (avatarId == Guid.Empty)
            {
                throw new ArgumentException("A player binding requires an Avatar ID.", nameof(avatarId));
            }
            if (!entityId.IsValid)
            {
                throw new ArgumentOutOfRangeException(nameof(entityId));
            }
            // 先检查两个方向。重复绑定或冲突均保留原有关系。
            if (_entities.ContainsKey(avatarId) || _avatars.ContainsKey(entityId))
            {
                throw new InvalidOperationException("The Avatar or battle entity is already bound.");
            }

            _entities.Add(avatarId, entityId);
            _avatars.Add(entityId, avatarId);
        }

        public bool Unbind(Guid avatarId)
        {
            if (!_entities.TryGetValue(avatarId, out var entityId))
            {
                return false;
            }
            _entities.Remove(avatarId);
            _avatars.Remove(entityId);
            return true;
        }

        public bool TryGetEntityId(Guid avatarId, out BattleEntityId entityId) => _entities.TryGetValue(avatarId, out entityId);

        public bool TryGetAvatarId(BattleEntityId entityId, out Guid avatarId) => _avatars.TryGetValue(entityId, out avatarId);

        public void Clear()
        {
            _entities.Clear();
            _avatars.Clear();
        }
    }
}
