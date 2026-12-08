using DE.Client.Entities;
using UnityEngine;

namespace Assets.Scripts.DE.Client.Framework
{
    public abstract partial class GameInstance
    {
        private void _UpdateAvatarMovement()
        {
            var space = CurrentSpaceEntity;
            if (space == null || !space.IsInitialized)
            {
                return;
            }
            foreach (var entity in space.Entities.Values)
            {
                if (entity is ClientAvatarEntity avatar && avatar.IsInitialized && !ReferenceEquals(avatar, PlayerAvatar))
                {
                    avatar.TransformCmpt.UpdateMovement(Time.deltaTime);
                }
            }
        }
    }
}
