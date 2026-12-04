using System;
using System.Linq;
using DE.Server.NativeBridge;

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
        /// <summary>读取当前世界的完整客户端视图；不修改空间关系、AOI 或实体生命周期。</summary>
        internal ClientWorldSnapshot CreateClientWorldSnapshot()
        {
            var space = CurrentSpace;
            if (space == null || !space.IsInitialized || Avatar.PendingDirtyProperties.Count != 0)
            {
                throw new InvalidOperationException("Client world snapshots require a valid current Space and flushed Avatar properties.");
            }
            var runtime = ManagedRuntimeState.RequireCurrentGameServerRuntimeState();
            var visible = space.AOISpace.GetVisibleAgents(Guid).Select(agent => runtime.Entities[agent.Id]).ToArray();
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
