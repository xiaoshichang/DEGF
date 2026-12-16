using DE.Share.Entities;
using System;
using System.Linq;
using DE.Server.NativeBridge;
using DE.Share.Data;
using DE.Share.DataFramework;
using DE.Share.Rpc;

namespace DE.Server.Entities
{
    public partial class ServerAvatarSpaceComponent : ServerEntityComponent
    {

        [EntityProperty(EntityPropertyFlag.ClientServer | EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent)]
        private Guid __SpaceId;

        [EntityProperty(EntityPropertyFlag.ClientServer | EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent)]
        private int __SpaceNo;

        private ServerAvatar Avatar => (ServerAvatar)OwnerEntity;
        private System.Guid Guid => Avatar.Guid;
        private EntityProxy Proxy => Avatar.Proxy;
        private EntityMailBox MailBox => Avatar.MailBox;

        /// <summary>当前空间；入场前和离场后为 null，禁止重复设置同一引用（包括 null）。</summary>
        public ServerSpace CurrentSpace
        {
            get => _currentSpace;
            internal set
            {
                if (ReferenceEquals(_currentSpace, value))
                {
                    throw new InvalidOperationException($"CurrentSpace is already set to this reference, avatarId={Guid}, spaceId={value?.Guid}.");
                }
                _currentSpace = value;
                IsSpaceEntryNotified = false;
                Avatar.OnCurrentSpaceChanged();
            }
        }

        // Real space entry publication and a particular client's world readiness have separate lifetimes.
        internal bool IsSpaceEntryNotified { get; private set; }

        private ServerSpace _currentSpace;

        /// <summary>初始化空间标识与本地字段，默认属性随后可由快照覆盖。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            _currentSpace = null;
            IsSpaceEntryNotified = false;
            __SpaceId = System.Guid.Empty;
            __SpaceNo = 0;
        }

        public void SetSpace(Guid spaceId, int spaceNo)
        {
            SpaceId = spaceId;
            SpaceNo = spaceNo;
        }

        /// <summary>停止未完成的空间请求，保留当前空间关系供后续依赖清理。</summary>
        protected override void PreUnInitialize()
        {
            CancelSpaceRequest();
            base.PreUnInitialize();
        }

        /// <summary>解除 Avatar 与当前空间的依赖关系。</summary>
        protected override void UnInitialize()
        {
            if (CurrentSpace != null)
            {
                CurrentSpace = null;
            }
            base.UnInitialize();
        }

        public virtual void OnBeforeEnterSpace(ServerSpace space)
        {
        }

        /// <summary>确认没有待同步的脏属性后，准备快照并向本人发送完整入场状态。</summary>
        public virtual void OnAfterEnterSpace(ServerSpace space)
        {
            // 入场快照要求没有待同步修改；违反前提时立即报错，不隐式同步或清空脏属性。
            int dirtyPropertyCount = Avatar.PendingDirtyProperties.Count;
            if (dirtyPropertyCount != 0)
            {
                throw new InvalidOperationException(
                    $"Cannot create the space entry snapshot with pending dirty properties, avatarId={Guid}, count={dirtyPropertyCount}.");
            }

            Avatar.SessionCmpt.SendSpaceSnapshot();
            IsSpaceEntryNotified = true;
        }

        public virtual void OnBeforeLeaveSpace(ServerSpace space)
        {
        }

        public virtual void OnAfterLeaveSpace(ServerSpace space)
        {
        }

        private sealed class SpaceRequest
        {
            public Guid RequestId;
            public Guid SpaceId;
            public int SpaceNo;
        }

        private SpaceRequest _spaceRequest;
        private ulong _spaceRequestTimer;
        private int _spaceRequestAttempts;

        /// <summary>客户端统一传送请求；复用空间分配、预校验和本地／跨 Game 传送流程。</summary>
        [ServerRpc]
        public void RequestTeleport(int spaceNo)
        {
            if (ManagedRuntimeState.RequireCurrent().ClusterConfig.Architecture != ClusterArchitecture.MMO
                || spaceNo <= 0 || spaceNo == SpaceNo
                || !DataRuntime.GetTable<SpaceDataTable>().GetRows().Any(row => row.Id.AsInt32() == spaceNo)
                || !RequestEnterSpaceByNo(spaceNo))
            {
                NotifySpaceEnterFailed("Teleport request was rejected");
            }
        }

        /// <summary>离开当前空间并保留本人和会话。传送和迁移仍由 Runtime 独立处理离场和回滚。</summary>
        public bool LeaveSpace()
        {
            var space = CurrentSpace;
            // 最后一名成员离场时，空间可能在成员变化回调中销毁。
            var spaceId = SpaceId;
            if (space == null || !space.AvatarManageCmpt.Leave(Avatar))
            {
                return false;
            }
            SetSpace(Guid.Empty, 0);
            if (Avatar.SessionCmpt.IsClientReady && !Avatar.IsLoggingOut)
            {
                Avatar.CallClient("OnLeaveSpace", spaceId);
            }
            return true;
        }

        public bool RequestEnterSpaceByNo(int spaceNo)
        {
            return spaceNo > 0 && BeginSpaceRequest(spaceNo, Guid.Empty);
        }

        public bool RequestEnterSpaceById(Guid spaceId)
        {
            return spaceId != Guid.Empty && BeginSpaceRequest(0, spaceId);
        }

        private bool BeginSpaceRequest(int spaceNo, Guid spaceId)
        {
            if (Avatar.IsLoggingOut || _spaceRequest != null || !Proxy.IsValid
                || Avatar.ImmigateCmpt.ImmigrationState != AvatarImmigrationState.Real)
            {
                return false;
            }
            _spaceRequest = new SpaceRequest
            {
                RequestId = Guid.NewGuid(),
                SpaceNo = spaceNo,
                SpaceId = spaceId,
            };
            _spaceRequestAttempts = 0;
            _spaceRequestTimer = DETimer.AddTimer(5000, SendSpaceRequest, true);
            SendSpaceRequest();
            return true;
        }

        private void SendSpaceRequest()
        {
            if (_spaceRequest == null)
            {
                return;
            }
            if (_spaceRequestAttempts++ >= 3)
            {
                CancelSpaceRequest();
                NotifySpaceEnterFailed("Space allocation timed out");
                return;
            }
            if (_spaceRequest.SpaceId != Guid.Empty)
            {
                ServerStubCaller.Call("SpaceStub", "RequestSpaceById", _spaceRequest.RequestId, MailBox, _spaceRequest.SpaceId);
            }
            else
            {
                ServerStubCaller.Call("SpaceStub", "RequestSpaceByNo", _spaceRequest.RequestId, MailBox, _spaceRequest.SpaceNo);
            }
        }

        [ServerRpc]
        public void OnRequestedSpaceReady(Guid requestId, EntityMailBox space, int spaceNo, string error)
        {
            var request = _spaceRequest;
            if (request == null || request.RequestId != requestId)
            {
                return;
            }
            CancelSpaceRequest();
            if (!string.IsNullOrEmpty(error))
            {
                NotifySpaceEnterFailed(error);
                return;
            }
            if (!space.IsValid || spaceNo <= 0 || !ManagedRuntimeState.RequireCurrent().GetGameServerIds().Contains(space.BindingGame)
                || (request.SpaceId != Guid.Empty && space.EntityId != request.SpaceId)
                || (request.SpaceId == Guid.Empty && spaceNo != request.SpaceNo))
            {
                NotifySpaceEnterFailed("Invalid Space allocation response");
                return;
            }
            EnterSpace(space);
        }

        /// <summary>使用服务端已解析的目标地址进入本地或跨 Game 空间，目标 Game 最终裁决准入。</summary>
        public void EnterSpace(EntityMailBox space)
        {
            if (CurrentSpace != null && CurrentSpace.Guid == space.EntityId)
            {
                NotifySpaceEnterFailed($"Space allocation returned the current Space, spaceId={space.EntityId}");
                return;
            }
            var runtime = ManagedRuntimeState.RequireCurrentGameServerRuntimeState();
            var teleportError = runtime.Teleport(Avatar, space);
            if (teleportError != TeleportErrorCode.Success)
            {
                NotifySpaceEnterFailed($"Failed to enter the requested Space, errorCode={teleportError}, "
                    + $"targetSpaceId={space.EntityId}, targetGame={space.BindingGame}");
            }
        }

        internal void CancelSpaceRequest()
        {
            _spaceRequest = null;
            if (_spaceRequestTimer != 0)
            {
                DETimer.CancelTimer(_spaceRequestTimer);
                _spaceRequestTimer = 0;
            }
        }

        /// <summary>尚未入场的 Avatar 按保存的空间标识或默认配置发起正常登录入场。</summary>
        internal void EnterLoginSpace()
        {
            bool accepted;
            if (SpaceId != Guid.Empty)
            {
                accepted = RequestEnterSpaceById(SpaceId);
            }
            else
            {
                int spaceNo = SpaceNo;
                if (spaceNo <= 0)
                {
                    spaceNo = DataRuntime.GetTable<SpaceDataTable>().GetRows().Where(row => row.PersistentCount > 0)
                        .OrderBy(row => row.Id.AsInt32()).FirstOrDefault()?.Id.AsInt32() ?? 0;
                }
                accepted = RequestEnterSpaceByNo(spaceNo);
            }
            if (!accepted)
            {
                NotifySpaceEnterFailed("No default Space is configured or entry is already in progress");
            }
        }

        internal void NotifySpaceEnterFailed(string error)
        {
            DELogger.Error(nameof(ServerAvatar), $"Space entry failed, avatarId={Guid}, error={error}.");
            Avatar.CallClient("NotifySpaceEnterFailed", error ?? "Space entry failed");
        }

    }
}
