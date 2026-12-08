using DE.Share.Entities;
using Assets.Scripts.DE.Client.Framework;
using DE.Share.Rpc;

namespace DE.Client.Entities
{
    public partial class ClientAvatarEntity : ClientEntity
    {
        public ClientAvatarEntity()
        {
        }

        public ClientAvatarEntity(object entityDocument) : base(entityDocument)
        {
        }

        /// <summary>初始化 Avatar 字段，并构造组件及其默认属性；此阶段不处理组件依赖。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            SpaceCmpt = AddComponent(new ClientAvatarSpaceComponent());
            TransformCmpt = AddComponent(new ClientAvatarTransformComponent());
        }

        [EntityComponent]
        public ClientAvatarSpaceComponent SpaceCmpt { get; private set; }
        [EntityComponent]
        public ClientAvatarTransformComponent TransformCmpt { get; private set; }

        /// <summary>网络属性包完整应用后同步实体根节点姿态，模型组件只负责资源加载。</summary>
        protected override void OnPropertiesApplied(EntityPropertyApplyContext context)
        {
            base.OnPropertiesApplied(context);
            TransformCmpt?.SynchronizeTransform();
        }

        public bool CallServer(string methodName, params object[] args)
        {
            uint methodId = RpcMethodId.Compute(methodName, args);
            byte[] argsPayload = RpcBinaryWriter.SerializeArguments(args);
            return AuthSystem.Instance.SendAvatarServerRpc(methodId, argsPayload);
        }
    }
}
