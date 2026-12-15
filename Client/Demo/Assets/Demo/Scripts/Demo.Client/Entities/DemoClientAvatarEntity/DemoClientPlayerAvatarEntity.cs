using DE.Client.Entities;
using DE.Share.Entities;

namespace Assets.Scripts.Demo.Client.Entities
{
    /// <summary>当前登录玩家的业务逻辑实体；空间表现由 SpaceSceneSystem 负责。</summary>
    [UnityEngine.Scripting.Preserve]
    public partial class DemoClientPlayerAvatarEntity : ClientPlayerAvatarEntity
    {
        [EntityComponent]
        public ClientAvatarBasicInfoComponent BasicInfo { get; private set; }

        public ClientPlayerAvatarMovementComponent MovementCmpt { get; private set; }

        public ClientAvatarAnimationComponent AnimationCmpt { get; private set; }

        /// <summary>先执行本人移动，再根据本帧位移驱动动画。</summary>
        protected override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            if (IsInitialized)
            {
                MovementCmpt.UpdateMovement(deltaTime);
                AnimationCmpt.UpdateAnimation(deltaTime);
            }
        }

        /// <summary>装配本人基础信息属性节点及纯客户端移动和动画组件。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            BasicInfo = AddComponent(new ClientAvatarBasicInfoComponent());
            MovementCmpt = AddComponent(new ClientPlayerAvatarMovementComponent());
            AnimationCmpt = AddComponent(new ClientAvatarAnimationComponent());
        }

        /// <summary>组件统一完成逆序清理后，解除本人业务组件引用。</summary>
        protected override void PostUnInitialize()
        {
            base.PostUnInitialize();
            BasicInfo = null;
            MovementCmpt = null;
            AnimationCmpt = null;
        }
    }
}
