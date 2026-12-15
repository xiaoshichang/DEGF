using DE.Share.Entities;
using DE.Client.Entities;

namespace Assets.Scripts.Demo.Client.Entities
{
    [UnityEngine.Scripting.Preserve]
    public partial class DemoClientAvatarEntity : ClientAvatarEntity
    {
        [EntityComponent]
        public ClientAvatarBasicInfoComponent BasicInfo { get; private set; }

        public ClientAvatarAnimationComponent AnimationCmpt { get; private set; }

        /// <summary>先由框架插值观察者姿态，再根据本帧位移驱动动画。</summary>
        protected override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            if (IsInitialized)
            {
                AnimationCmpt.UpdateAnimation(deltaTime);
            }
        }

        /// <summary>装配基础信息属性节点及纯客户端动画组件。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            BasicInfo = AddComponent(new ClientAvatarBasicInfoComponent());
            AnimationCmpt = AddComponent(new ClientAvatarAnimationComponent());
        }

        /// <summary>组件逆序清理后解除业务组件引用。</summary>
        protected override void PostUnInitialize()
        {
            base.PostUnInitialize();
            BasicInfo = null;
            AnimationCmpt = null;
        }
    }
}
