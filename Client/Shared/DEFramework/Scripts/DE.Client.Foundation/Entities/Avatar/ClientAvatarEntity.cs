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

        /// <summary>观察者逐帧追赶服务器姿态；本人由业务实体驱动本地移动，不执行观察者插值。</summary>
        protected override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            if (IsInitialized && !(this is ClientPlayerAvatarEntity))
            {
                TransformCmpt.UpdateMovement(deltaTime);
            }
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

        /// <summary>快照恢复时重建根节点姿态；普通属性 Patch 不再驱动连续移动表现。</summary>
        protected override void OnPropertiesApplied(EntityPropertyApplyContext context)
        {
            base.OnPropertiesApplied(context);
            if (context.Mode == EntitySerializationMode.Snapshot)
            {
                TransformCmpt?.SynchronizeTransform();
            }
        }

        public bool CallServer(string methodName, params object[] args)
        {
            uint methodId = RpcMethodId.Compute(methodName, args);
            byte[] argsPayload = RpcBinaryWriter.SerializeArguments(args);
            return AuthModule.Instance.SendAvatarServerRpc(methodId, argsPayload);
        }
    }
}
