using DE.Client.Entities;
using DE.Share.Entities;

namespace Assets.Scripts.Demo.Client.Entities
{
    /// <summary>当前登录玩家的业务逻辑实体；空间表现由 DemoSpaceGameplaySystem 负责。</summary>
    [UnityEngine.Scripting.Preserve]
    public partial class DemoClientPlayerAvatarEntity : ClientPlayerAvatarEntity
    {
        [EntityComponent]
        public ClientAvatarBasicInfoComponent BasicInfo { get; private set; }

        /// <summary>装配本人业务组件，复用普通 Avatar 相同的基础信息属性节点。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            BasicInfo = AddComponent(new ClientAvatarBasicInfoComponent());
        }

    }
}
