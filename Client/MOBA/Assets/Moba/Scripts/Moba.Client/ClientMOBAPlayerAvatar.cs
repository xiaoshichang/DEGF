using DE.Client.Entities;
using DE.Share.Entities;
using UnityEngine.Scripting;

namespace Moba.Client
{
    [Preserve]
    public partial class ClientMOBAPlayerAvatar : ClientPlayerAvatar, IRoomMember
    {
        [EntityProperty(EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent)]
        private string __Name = string.Empty;

        [EntityProperty(EntityPropertyFlag.AllClients)]
        private int __SeatId;

        [EntityProperty(EntityPropertyFlag.AllClients)]
        private int __HeroId;

        [EntityProperty(EntityPropertyFlag.AllClients)]
        private bool __Ready;
    }
}
