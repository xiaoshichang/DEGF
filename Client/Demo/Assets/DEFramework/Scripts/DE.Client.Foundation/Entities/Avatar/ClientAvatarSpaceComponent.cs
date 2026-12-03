using DE.Share.Entities;
using System;

namespace DE.Client.Entities
{
    public partial class ClientAvatarSpaceComponent : ClientEntityComponent
    {
        public ClientSpaceEntity Space { get; private set; }
        private long _spaceChange;

        /// <summary>初始化空间标识与本地字段，默认属性随后可由快照覆盖。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            __SpaceId = System.Guid.Empty;
            __SpaceNo = 0;
            Space = null;
        }

        /// <summary>停止实体活动前解除空间成员关系，不销毁 Avatar 自身。</summary>
        protected override void PreUnInitialize()
        {
            LeaveSpace();
            base.PreUnInitialize();
        }

        public void EnterSpace(ClientSpaceEntity space, byte[] ownerSnapshot = null)
        {
            if (space == null || !space.IsInitialized)
            {
                throw new ArgumentException("An initialized Space is required.", nameof(space));
            }
            if (ReferenceEquals(Space, space))
            {
                return;
            }
            long change = ++_spaceChange;
            _DetachSpace();
            if (change != _spaceChange || !space.IsInitialized)
            {
                return;
            }
            Space = space;
            __SpaceId = space.Guid;
            __SpaceNo = space.SpaceNo;
            space.AddMember(OwnerEntity, false);
            if (ownerSnapshot != null)
            {
                EntitySerializer.ApplySnapshot(OwnerEntity, EntitySerializationProfile.Owner, ownerSnapshot);
            }
            if (change != _spaceChange || !ReferenceEquals(Space, space))
            {
                return;
            }
            if (__SpaceId != space.Guid || __SpaceNo != space.SpaceNo)
            {
                throw new InvalidOperationException("Avatar snapshot does not match the target Space.");
            }
            space.NotifyMemberAdded(OwnerEntity);
        }

        public void LeaveSpace()
        {
            _spaceChange++;
            _DetachSpace();
        }

        private void _DetachSpace()
        {
            var previous = Space;
            Space = null;
            __SpaceId = System.Guid.Empty;
            __SpaceNo = 0;
            previous?.RemoveMember(OwnerEntity);
        }

        [EntityProperty(EntityPropertyFlag.ClientServer | EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent)]
        private Guid __SpaceId;

        [EntityProperty(EntityPropertyFlag.ClientServer | EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent)]
        private int __SpaceNo;

    }
}
