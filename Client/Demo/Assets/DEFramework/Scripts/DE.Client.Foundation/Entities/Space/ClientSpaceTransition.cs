using System.Collections.Generic;

namespace DE.Client.Entities
{
    /// <summary>逻辑入场时固定的空间及成员引用，成员集合不随后续出入场变化。</summary>
    public sealed class ClientSpaceSnapshot
    {
        internal ClientSpaceSnapshot(ClientSpaceEntity space)
        {
            Space = space;
            Entities = new List<ClientEntity>(space.Entities.Values).AsReadOnly();
        }

        public ClientSpaceEntity Space { get; }
        public IReadOnlyList<ClientEntity> Entities { get; }
    }

    /// <summary>一次已完成逻辑关系构建的入场；旧实体由业务系统结束生命周期。</summary>
    public sealed class ClientSpaceTransition
    {
        internal ClientSpaceTransition(ClientPlayerAvatarEntity player, long sequence, ClientSpaceSnapshot oldSpace,
            IReadOnlyList<ClientSpaceSnapshot> previousSpaces, ClientSpaceSnapshot newSpace)
        {
            PlayerAvatar = player;
            Sequence = sequence;
            OldSpace = oldSpace;
            PreviousSpaces = new List<ClientSpaceSnapshot>(previousSpaces).AsReadOnly();
            NewSpace = newSpace;
        }

        public ClientPlayerAvatarEntity PlayerAvatar { get; }
        public long Sequence { get; }
        public ClientSpaceSnapshot OldSpace { get; }
        public ClientSpaceSnapshot NewSpace { get; }
        // 包括被连续切图跳过、尚未销毁的空间，防止替换 pending 时丢失清理责任。
        public IReadOnlyList<ClientSpaceSnapshot> PreviousSpaces { get; }
    }
}
