using System.Linq;
using DE.Server.Entities;

namespace DE.Server.NativeBridge
{
    public sealed partial class GameServerRuntimeState
    {
        private const int PropertySynchronizationIntervalMilliseconds = 100;
        private ulong _propertySynchronizationTimer;

        private void StartPropertySynchronization()
        {
            if (_propertySynchronizationTimer == 0)
            {
                _propertySynchronizationTimer = DETimer.AddTimer(
                    PropertySynchronizationIntervalMilliseconds, SynchronizeEntityProperties, true);
            }
        }

        private void StopPropertySynchronization()
        {
            if (_propertySynchronizationTimer != 0)
            {
                DETimer.CancelTimer(_propertySynchronizationTimer);
                _propertySynchronizationTimer = 0;
            }
        }

        private void SynchronizeEntityProperties()
        {
            // Avatar 和 Space 都已注册到本 Game。仅对有变化的实体取快照，避免同步期间遍历活动注册表。
            var dirty = Entities.Values
                .Where(entity => (entity is ServerAvatar or ServerSpace) && entity.PendingDirtyProperties.Count != 0)
                .ToArray();
            foreach (var entity in dirty)
            {
                if (entity is ServerAvatar avatar ? ServerEntity.CanSynchronizeAvatar(avatar) : entity.IsInitialized)
                {
                    entity.SynchronizeProperties(this);
                }
            }
        }
    }
}
