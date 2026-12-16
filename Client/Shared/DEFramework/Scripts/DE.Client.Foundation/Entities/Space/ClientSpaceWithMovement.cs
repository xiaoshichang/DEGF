using DE.Share.Network;

namespace DE.Client.Entities
{
    /// <summary>只将当前场景的移动消息应用到对应的本人或观察者。</summary>
    public abstract partial class ClientSpaceWithMovement : ClientSpace
    {
        internal void ApplyMovement(ClientPlayerAvatarWithMovement player, in AvatarMovementState state, bool correction)
        {
            if (state.SpaceId != Guid)
            {
                return;
            }

            if (correction)
            {
                player.TransformCmpt.ApplyMovement(state.Position, state.Rotation, true);
            }
            else if (Entities.TryGetValue(state.EntityId, out var entity) && entity is ClientAvatarWithMovement avatar && avatar.IsInitialized)
            {
                avatar.TransformCmpt.ApplyMovement(state.Position, state.Rotation, false);
            }
        }
    }
}
