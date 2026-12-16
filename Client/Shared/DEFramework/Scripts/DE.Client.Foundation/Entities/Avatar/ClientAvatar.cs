using DE.Share.Entities;
using Assets.Scripts.DE.Client.Framework;
using DE.Share.Rpc;

namespace DE.Client.Entities
{
    public partial class ClientAvatar : ClientEntity
    {
        public ClientAvatar()
        {
        }

        public ClientAvatar(object entityDocument) : base(entityDocument)
        {
        }

        /// <summary>初始化 Avatar 字段，并构造组件及其默认属性；此阶段不处理组件依赖。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            SpaceCmpt = AddComponent(new ClientAvatarSpaceComponent());
        }

        [EntityComponent]
        public ClientAvatarSpaceComponent SpaceCmpt { get; private set; }

        public bool CallServer(string methodName, params object[] args)
        {
            uint methodId = RpcMethodId.Compute(methodName, args);
            byte[] argsPayload = RpcBinaryWriter.SerializeArguments(args);
            return AuthModule.Instance.SendAvatarServerRpc(methodId, argsPayload);
        }
    }
}
