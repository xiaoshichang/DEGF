using System;
using DE.Server.NativeBridge;
using DE.Share.Foundation;
using DE.Share.Rpc;

namespace DE.Server.Entities
{
    public enum AvatarClientDetachReason
    {
        Disconnected = 1,
        ReplacedByNewLogin = 2,
    }

    public enum AvatarClientSessionState
    {
        Detached,
        Initializing,
        Ready,
    }

    public partial class ServerAvatarSessionComponent : ServerEntityComponent
    {
        // 每个 Game 进程共享一个时间源标识，迁移或进程重启后客户端重新采样。
        private static readonly Guid TimeSource = System.Guid.NewGuid();
        private ServerAvatar Avatar => (ServerAvatar)OwnerEntity;
        public ulong ClientSessionId { get; private set; }
        public ulong LastAcceptedClientSessionId { get; private set; }
        public AvatarClientSessionState SessionState { get; private set; }
        public bool IsClientReady => SessionState == AvatarClientSessionState.Ready;

        /// <summary>准备本地客户端会话状态，不将连接信息加入实体属性树。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            ClientSessionId = 0;
            LastAcceptedClientSessionId = 0;
            SessionState = AvatarClientSessionState.Detached;
        }

        /// <summary>实体结束生命周期时先停止该实体的客户端输出。</summary>
        protected override void PreUnInitialize()
        {
            ClientSessionId = 0;
            SessionState = AvatarClientSessionState.Detached;
            base.PreUnInitialize();
        }

        internal bool AcceptClientSession(ulong clientSessionId)
        {
            if (clientSessionId == 0 || clientSessionId <= LastAcceptedClientSessionId)
            {
                return false;
            }
            ClientSessionId = clientSessionId;
            LastAcceptedClientSessionId = clientSessionId;
            SessionState = AvatarClientSessionState.Initializing;
            return true;
        }

        internal bool DetachClientSession(ulong clientSessionId)
        {
            if (clientSessionId == 0 || ClientSessionId != clientSessionId)
            {
                return false;
            }
            ClientSessionId = 0;
            SessionState = AvatarClientSessionState.Detached;
            return true;
        }

        internal void RestoreClientSession(ulong clientSessionId, ulong lastAcceptedClientSessionId, bool ready)
        {
            ClientSessionId = clientSessionId;
            LastAcceptedClientSessionId = Math.Max(clientSessionId, lastAcceptedClientSessionId);
            SessionState = clientSessionId == 0 ? AvatarClientSessionState.Detached
                : ready ? AvatarClientSessionState.Ready : AvatarClientSessionState.Initializing;
        }

        /// <summary>初始化本人及可选的已有空间。没有空间时也可完成会话初始化。</summary>
        internal void InitializeClientWorld()
        {
            if (SessionState != AvatarClientSessionState.Initializing)
            {
                return;
            }
            Avatar.SynchronizeProperties(ManagedRuntimeState.RequireCurrentGameServerRuntimeState());
            SendSpaceSnapshot();
        }

        internal void SendSpaceSnapshot()
        {
            if (ClientSessionId == 0)
            {
                return;
            }
            var sessionId = ClientSessionId;
            var initialize = SessionState == AvatarClientSessionState.Initializing;
            var snapshot = Avatar.SpaceCmpt.CreateClientWorldSnapshot();
            var args = initialize
                ? new object[] { sessionId, snapshot.SpaceType, snapshot.SpaceData, snapshot.OwnerData, snapshot.EntityTypes, snapshot.EntityData }
                : new object[] { snapshot.SpaceType, snapshot.SpaceData, snapshot.OwnerData, snapshot.EntityTypes, snapshot.EntityData };
            var method = initialize ? "InitializeClientWorld" : "OnEnterSpace";
            bool sent = AvatarRpcCaller.CallClient(Avatar, RpcMethodId.Compute(method, args), RpcBinaryWriter.SerializeArguments(args),
                initialize ? ClientRpcDeliveryKind.WorldInitialization : ClientRpcDeliveryKind.Normal);
            if (initialize && sent && ClientSessionId == sessionId)
            {
                SessionState = AvatarClientSessionState.Ready;
            }
        }

        [ServerRpc]
        public void RequestTimeSync(int sequence, ulong sent)
        {
            ulong received = (ulong)MonotonicTime.NowMicroseconds;
            Avatar.CallClient("OnTimeSync", sequence, sent, TimeSource, received, (ulong)MonotonicTime.NowMicroseconds);
        }

        [ServerRpc]
        public virtual void OnAvatarLoginFinish()
        {
#if DEBUG
            DELogger.Info(nameof(ServerAvatar), $"Avatar login registration finished, avatarId={Avatar.Guid}.");
#endif
        }

        [ServerRpc]
        public virtual void OnAvatarClientAttached(ulong clientSessionId)
        {
#if DEBUG
            DELogger.Info(nameof(ServerAvatar), $"Avatar client attached, avatarId={Avatar.Guid}, clientSessionId={clientSessionId}.");
#endif
        }

        [ServerRpc]
        public virtual void OnAvatarClientDetached(ulong clientSessionId, AvatarClientDetachReason reason)
        {
            if (!ManagedRuntimeState.RequireCurrentGameServerRuntimeState().DetachAvatarClientSession(Avatar, clientSessionId))
            {
                return;
            }
            Avatar.OnClientDetached(reason);
#if DEBUG
            DELogger.Info(nameof(ServerAvatar), $"Avatar client detached, avatarId={Avatar.Guid}, clientSessionId={clientSessionId}, reason={reason}.");
#endif
        }
    }
}
