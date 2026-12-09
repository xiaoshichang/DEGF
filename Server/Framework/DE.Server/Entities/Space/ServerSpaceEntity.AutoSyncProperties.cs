using System.Linq;
using DE.Server.NativeBridge;

namespace DE.Server.Entities
{
    public partial class ServerSpaceEntity
    {
        private const int PropertySynchronizationIntervalMilliseconds = 100;
        private ulong _propertySynchronizationTimer;

        private void StartPropertySynchronization()
        {
            _propertySynchronizationTimer = DETimer.AddTimer(
                PropertySynchronizationIntervalMilliseconds, SynchronizeMemberProperties, true);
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
                if (CanSynchronizeAvatar(avatar) && avatar.AutoSyncProperty)
                {
                    avatar.SynchronizeProperties(runtime);
                }
            }
        }
    }
}
