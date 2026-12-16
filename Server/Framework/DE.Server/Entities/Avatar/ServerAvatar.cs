using DE.Share.Entities;
using DE.Share.Rpc;

namespace DE.Server.Entities
{
    public partial class ServerAvatar : ServerEntity
    {
        public override bool AutoSyncProperty => true;

        public ServerAvatar()
        {
        }

        public ServerAvatar(object entityDocument) : base(entityDocument)
        {
        }

        /// <summary>初始化 Avatar 字段，并构造组件及其默认属性；此阶段不处理组件依赖。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            ImmigateCmpt = AddComponent(new ServerAvatarImmigateComponent());
            SpaceCmpt = AddComponent(new ServerAvatarSpaceComponent());
            SessionCmpt = AddComponent(new ServerAvatarSessionComponent());
        }

        [EntityComponent]
        public ServerAvatarSessionComponent SessionCmpt { get; private set; }
        [EntityComponent]
        public ServerAvatarImmigateComponent ImmigateCmpt { get; private set; }
        [EntityComponent]
        public ServerAvatarSpaceComponent SpaceCmpt { get; private set; }

        /// <summary>当前会话已解除绑定，业务可释放等待中的席位。</summary>
        protected internal virtual void OnClientDetached(AvatarClientDetachReason reason)
        {
        }

        internal virtual void OnCurrentSpaceChanged()
        {
        }
        
        public override bool IsAllowImmigrate() => true;

        public EntityProxy Proxy { get; private set; }

        internal void AttachToGateServer(string bindingGate)
        {
            Proxy = new EntityProxy(Guid, bindingGate);
        }

        public bool CallClient(string methodName, params object[] args)
        {
            uint methodId = RpcMethodId.Compute(methodName, args);
            byte[] argsPayload = RpcBinaryWriter.SerializeArguments(args);
            return AvatarRpcCaller.CallClient(this, methodId, argsPayload);
        }

    }
}
