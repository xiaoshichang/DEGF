using System;
using System.Linq;

namespace DE.Server.Entities
{
    internal sealed class ClientWorldSnapshot
    {
        internal string SpaceType;
        internal byte[] SpaceData;
        internal byte[] OwnerData;
        internal string[] EntityTypes;
        internal byte[][] EntityData;
    }

    public partial class ServerAvatarSpaceComponent
    {
        /// <summary>读取当前世界的完整客户端视图；不修改空间关系、可见性或实体生命周期。</summary>
        internal ClientWorldSnapshot CreateClientWorldSnapshot()
        {
            var space = CurrentSpace;
            if (Avatar.PendingDirtyProperties.Count != 0 || (space != null && !space.IsInitialized))
            {
                throw new InvalidOperationException("Client world snapshots require flushed Avatar properties and an initialized Space when present.");
            }
            if (space == null)
            {
                return new ClientWorldSnapshot
                {
                    SpaceType = string.Empty,
                    SpaceData = Array.Empty<byte>(),
                    OwnerData = EntitySerializer.SerializeSnapshot(Avatar, EntitySerializationProfile.Owner),
                    EntityTypes = Array.Empty<string>(),
                    EntityData = Array.Empty<byte[]>(),
                };
            }
            var visible = space.GetVisibleEntities(Avatar).ToArray();
            return new ClientWorldSnapshot
            {
                SpaceType = space.GetType().Name,
                SpaceData = EntitySerializer.SerializeSnapshot(space, EntitySerializationProfile.Observer),
                OwnerData = EntitySerializer.SerializeSnapshot(Avatar, EntitySerializationProfile.Owner),
                EntityTypes = visible.Select(entity => entity.GetType().Name).ToArray(),
                EntityData = visible.Select(entity => EntitySerializer.SerializeSnapshot(entity, EntitySerializationProfile.Observer)).ToArray(),
            };
        }
    }
}
