using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Core;
using Assets.Scripts.DE.Client.Framework;
using DE.Share.Rpc;

namespace DE.Client.Entities
{
    public partial class ClientPlayerAvatar
    {
        public event Action<string> SpaceEnterFailed;

        [ClientRpc]
        public void InitializeClientWorld(
            ulong clientSessionId, string spaceType, byte[] spaceData, byte[] ownerData, string[] entityTypes, byte[][] entityData)
        {
            if (!_clientSessionBound || ClientSessionId != clientSessionId || _worldInitializationReceived || !IsCurrentPlayer())
            {
                return;
            }

            // 先占用本会话的初始化入口，避免快照和实体初始化回调重入时重复构建世界。
            _worldInitializationReceived = true;
            if (spaceType == string.Empty)
            {
                if (spaceData.Length != 0 || entityTypes.Length != 0 || entityData.Length != 0)
                {
                    throw new ArgumentException("A world without a Space cannot contain Space or observer data.");
                }
                EntitySerializer.ApplySnapshot(this, EntitySerializationProfile.Owner, ownerData);
                if (IsCurrentPlayer())
                {
                    IsClientWorldInitialized = true;
                }
                return;
            }
            ApplySpaceSnapshot(spaceType, spaceData, ownerData, entityTypes, entityData);
        }

        [ClientRpc]
        public void OnEnterSpace(string spaceType, byte[] spaceData, byte[] ownerData, string[] entityTypes, byte[][] entityData)
        {
            ApplySpaceSnapshot(spaceType, spaceData, ownerData, entityTypes, entityData);
        }

        /// <summary>主动离场只释放目标空间和观察者，本人仍可在无空间状态收发消息。</summary>
        [ClientRpc]
        public void OnLeaveSpace(Guid spaceId)
        {
            var space = SpaceCmpt.Space;
            if (!IsCurrentPlayer() || space == null || space.Guid != spaceId)
            {
                return;
            }
            var game = GameInstance.Instance;
            IsSpaceEntryComplete = false;
            game.SetCurrentSpaceEntity(null);
            SpaceCmpt.LeaveSpace();
            DestroyRetiredSpace(space);
            if (IsCurrentPlayer())
            {
                game.NotifyCurrentSpaceChanged();
            }
        }

        private void ApplySpaceSnapshot(string spaceType, byte[] spaceData, byte[] ownerData, string[] entityTypes, byte[][] entityData)
        {
            if (!IsCurrentPlayer())
            {
                return;
            }
            IsSpaceEntryComplete = false;
            var game = GameInstance.Instance;
            ClientSpaceSnapshot oldSpace = null;
            var previousSpaces = new List<ClientSpaceSnapshot>();
            foreach (var previous in _spaces)
            {
                var snapshot = new ClientSpaceSnapshot(previous);
                previousSpaces.Add(snapshot);
                if (ReferenceEquals(previous, game.CurrentSpaceEntity))
                {
                    oldSpace = snapshot;
                }
            }
            var space = (ClientSpace)ClientEntityFactory.Create(spaceType, spaceData);
            if (space == null)
            {
                return;
            }
            if (!IsCurrentPlayer())
            {
                space.UnInitializeEntity();
                return;
            }
            _spaces.Add(space);

            // CurrentSpaceEntity 始终是最新逻辑状态，属性应用回调也能读取目标空间。
            game.SetCurrentSpaceEntity(space);
            SpaceCmpt.EnterSpace(space, ownerData);
            if (!IsCurrentPlayer())
            {
                return;
            }
            if (entityTypes.Length != entityData.Length)
            {
                throw new ArgumentException("Visible entity types and snapshots must have matching lengths.");
            }
            for (int index = 0; index < entityTypes.Length; index++)
            {
                var entity = ClientEntityFactory.Create(entityTypes[index], entityData[index]);
                if (entity == null)
                {
                    return;
                }
                if (!IsCurrentPlayer())
                {
                    entity.UnInitializeEntity();
                    return;
                }
                space.Add(entity);
                if (!IsCurrentPlayer())
                {
                    return;
                }
            }

            // 逻辑关系已完整建立，GameSystem 才能开始追赶表现；此处不加载资源。
            IsClientWorldInitialized = true;
            IsSpaceEntryComplete = true;
            game.NotifySpaceEntered(new ClientSpaceTransition(this, oldSpace, previousSpaces, new ClientSpaceSnapshot(space)));
            if (IsCurrentPlayer())
            {
                game.NotifyCurrentSpaceChanged();
            }
        }

        private bool IsCurrentPlayer()
        {
            return IsInitialized && !_resettingSpace
                && ReferenceEquals(GameInstance.Instance?.PlayerAvatar, this);
        }

        [ClientRpc]
        public void NotifySpaceEntityAppeared(Guid spaceId, string entityType, byte[] entityData)
        {
            var space = SpaceCmpt.Space;
            if (space != null && space.Guid == spaceId && IsCurrentPlayer())
            {
                var entity = ClientEntityFactory.Create(entityType, entityData);
                if (entity == null)
                {
                    return;
                }
                if (!IsCurrentPlayer() || !space.IsInitialized || !ReferenceEquals(SpaceCmpt.Space, space))
                {
                    entity.UnInitializeEntity();
                    return;
                }
                space.Add(entity);
            }
        }

        [ClientRpc]
        public void NotifySpaceEntityDisappeared(Guid spaceId, Guid entityId)
        {
            var space = SpaceCmpt.Space;
            if (space != null && space.Guid == spaceId && entityId != Guid)
            {
                space.Remove(entityId);
            }
        }

        [ClientRpc]
        public void NotifySpaceEnterFailed(string error)
        {
            if (!IsCurrentPlayer())
            {
                return;
            }
            // 服务器拒绝新请求不改变已确认的逻辑空间，不定义本地加载失败流程。
            DELogger.Error(error);
            SpaceEnterFailed?.Invoke(error);
        }
    }
}
