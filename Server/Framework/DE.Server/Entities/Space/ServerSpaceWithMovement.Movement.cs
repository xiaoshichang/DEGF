using System.Linq;
using DE.Server.NativeBridge;
using DE.Share.Network;

namespace DE.Server.Entities
{
    public partial class ServerSpaceWithMovement
    {
        private ulong _movementSynchronizationTimer;

        private void StartMovementSynchronization()
        {
            _movementSynchronizationTimer = DETimer.AddTimer(
                AvatarMovementProtocol.BroadcastIntervalMilliseconds, SynchronizeMemberMovement, true);
        }

        private void StopMovementSynchronization()
        {
            if (_movementSynchronizationTimer != 0)
            {
                DETimer.CancelTimer(_movementSynchronizationTimer);
                _movementSynchronizationTimer = 0;
            }
        }

        private void SynchronizeMemberMovement()
        {
            if (!IsInitialized)
            {
                return;
            }
            var runtime = ManagedRuntimeState.RequireCurrentGameServerRuntimeState();
            foreach (ServerAvatarWithMovement avatar in AvatarManageCmpt.Avatars.Values.ToArray())
            {
                if (CanSynchronizeAvatar(avatar))
                {
                    avatar.TransformCmpt.SynchronizeMovement(runtime);
                }
            }
        }
    }
}
