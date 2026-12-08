using System.Linq;
using DE.Server.NativeBridge;
using DE.Share.Network;

namespace DE.Server.Entities
{
    public partial class ServerSpaceEntity
    {
        private ulong _propertySynchronizationTimer;

        private void StartPropertySynchronization()
        {
            _propertySynchronizationTimer = DETimer.AddTimer(
                AvatarMovementProtocol.SynchronizationIntervalMilliseconds, SynchronizeMemberProperties, true);
        }

        private void StopPropertySynchronization()
        {
            if (_propertySynchronizationTimer != 0)
            {
                DETimer.CancelTimer(_propertySynchronizationTimer);
                _propertySynchronizationTimer = 0;
            }
        }

        private void SynchronizeMemberProperties()
        {
            if (!IsInitialized)
            {
                return;
            }
            var runtime = ManagedRuntimeState.RequireCurrentGameServerRuntimeState();
            foreach (var avatar in AvatarManageCmpt.Avatars.Values.ToArray())
            {
                if (CanSynchronizeAvatar(avatar))
                {
                    avatar.TransformCmpt.SynchronizeMovement(runtime);
                    if (avatar.AutoSyncProperty)
                    {
                        avatar.SynchronizeProperties(runtime);
                    }
                }
            }
        }
    }
}
