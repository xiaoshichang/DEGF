using DE.Share.Entities;

namespace DE.Server.Entities
{
    /// <summary>在通用玩家会话和空间关系上增加姿态与 AOI。</summary>
    public abstract partial class ServerAvatarWithMovement : ServerAvatar
    {
        [EntityComponent]
        public ServerAvatarTransformComponent TransformCmpt { get; private set; }

        [EntityComponent]
        public ServerAvatarAOIAgentComponent AOIAgentCmpt { get; private set; }

        /// <summary>先构造姿态组件，AOI Agent 在属性恢复后读取其位置。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            TransformCmpt = AddComponent(new ServerAvatarTransformComponent());
            AOIAgentCmpt = AddComponent(new ServerAvatarAOIAgentComponent());
        }

        internal override void OnCurrentSpaceChanged()
        {
            TransformCmpt.ResetMovementValidation();
        }
    }
}
