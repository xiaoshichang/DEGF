using System;
using System.Collections.Generic;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>按服务端下发的本局映射查询玩家和主控单位。</summary>
    public sealed class ClientBattlePlayers
    {
        private readonly BattlePlayerBindings _players = new BattlePlayerBindings();
        private Guid _localAvatarId;

        private readonly Action _onControlLost;
        internal ClientBattlePlayers(Action onControlLost) => _onControlLost = onControlLost;

        /// <summary>只为开局名单中的真人建立双向映射，AI 没有局外身份。</summary>
        internal void Init(Guid localAvatarId, IReadOnlyList<HeroInitData> heroes)
        {
            _localAvatarId = localAvatarId;
            foreach (var hero in heroes)
            {
                if (!hero.Seat.IsAI)
                {
                    BindPlayer(hero.Seat.AvatarId, hero.EntityId);
                }
            }
        }

        /// <summary>应用已确认属于本局的权威映射，客户端不分配实体编号。</summary>
        public void BindPlayer(Guid avatarId, BattleEntityId entityId)
        {
            if (_localAvatarId == Guid.Empty)
            {
                throw new InvalidOperationException("Only an active battle can bind players.");
            }
            _players.Bind(avatarId, entityId);
        }

        public bool TryGetLocalEntityId(out BattleEntityId entityId) => _players.TryGetEntityId(_localAvatarId, out entityId);

        public bool TryGetEntityId(Guid avatarId, out BattleEntityId entityId) => _players.TryGetEntityId(avatarId, out entityId);

        public bool TryGetAvatarId(BattleEntityId entityId, out Guid avatarId) => _players.TryGetAvatarId(entityId, out avatarId);

        public bool UnbindPlayer(Guid avatarId)
        {
            if (!_players.Unbind(avatarId))
            {
                return false;
            }
            if (avatarId == _localAvatarId)
            {
                _onControlLost();
            }
            return true;
        }

        internal void UnInit()
        {
            _players.Clear();
            _localAvatarId = Guid.Empty;
        }
    }
}
