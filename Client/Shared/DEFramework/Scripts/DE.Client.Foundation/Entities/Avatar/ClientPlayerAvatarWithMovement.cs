using DE.Share.Entities;

namespace DE.Client.Entities
{
    /// <summary>本人通过移动上报和服务端校正维护姿态。</summary>
    public abstract partial class ClientPlayerAvatarWithMovement : ClientPlayerAvatar
    {
        [EntityComponent]
        public ClientAvatarTransformComponent TransformCmpt { get; private set; }

        /// <summary>在通用空间关系之外装配姿态组件。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            TransformCmpt = AddComponent(new ClientAvatarTransformComponent());
        }

        /// <summary>完整快照恢复后重建根节点姿态。</summary>
        protected override void OnPropertiesApplied(EntityPropertyApplyContext context)
        {
            base.OnPropertiesApplied(context);
            if (context.Mode == EntitySerializationMode.Snapshot)
            {
                TransformCmpt.SynchronizeTransform();
            }
        }
    }
}
