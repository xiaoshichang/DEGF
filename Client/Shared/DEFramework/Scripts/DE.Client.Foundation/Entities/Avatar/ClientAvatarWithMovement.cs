using DE.Share.Entities;

namespace DE.Client.Entities
{
    /// <summary>观察者逐帧追赶服务器下发的目标姿态。</summary>
    public abstract partial class ClientAvatarWithMovement : ClientAvatar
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

        /// <summary>只对其他玩家的 Avatar 执行姿态插值。</summary>
        protected override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            if (IsInitialized)
            {
                TransformCmpt.UpdateMovement(deltaTime);
            }
        }
    }
}
