using DE.Client.Entities;

namespace Assets.Scripts.Demo.Client.Entities
{
    [UnityEngine.Scripting.Preserve]
    public partial class DemoClientNpcEntity : ClientNpcEntity
    {
        public ClientNpcBasicInfoComponent BasicInfo { get; private set; }

        /// <summary>装配 Npc 的本地基础信息组件，模型路径由该业务组件选择。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            BasicInfo = AddComponent(new ClientNpcBasicInfoComponent());
        }

        /// <summary>组件完成清理后解除本地基础信息引用。</summary>
        protected override void PostUnInitialize()
        {
            base.PostUnInitialize();
            BasicInfo = null;
        }
    }
}
