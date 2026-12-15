using System;
using Assets.Scripts.DE.Client.Core;
using DE.Share.Rpc;

namespace DE.Client.Entities
{
    public partial class ClientPlayerAvatarEntity
    {
        [ClientRpc]
        public void OnEntityPropertyPatch(Guid entityId, int profileValue, byte[] data)
        {
            var profile = (EntitySerializationProfile)profileValue;
            var space = SpaceCmpt.Space;
            ClientEntity target = entityId == Guid ? this : null;
            if (target == null && space != null)
            {
                target = space.Guid == entityId ? space
                    : space.Entities.TryGetValue(entityId, out var entity) ? entity : null;
            }
            if (target == null)
            {
                // Departed entities have no live property tree. Avatar creation still precedes all Avatar RPCs.
                return;
            }
            if (profile != (ReferenceEquals(target, this) ? EntitySerializationProfile.Owner : EntitySerializationProfile.Observer)
                || !EntitySerializer.TryApplyPatch(target, profile, data))
            {
                DELogger.Error("Rejected entity property patch, entityId=" + entityId + ", profile=" + profileValue);
            }
        }
    }
}
