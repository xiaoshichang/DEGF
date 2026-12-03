using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Core;
using Assets.Scripts.DE.Client.Framework;
using DE.Share.Rpc;

namespace DE.Client.Entities
{
    public partial class ClientPlayerAvatarEntity
    {
        [ClientRpc]
        public void OnEnterSpace(string spaceType, byte[] spaceData, byte[] ownerData, string[] entityTypes, byte[][] entityData)
        {
            if (_resettingSpace)
            {
                return;
            }
            long sequence = ++SpaceEntrySequence;
            IsSpaceEntryComplete = false;
            if (!IsEntryCurrent(sequence))
            {
                return;
            }
            var previousSpaces = new List<ClientSpaceEntity>(_spaces);
            var space = (ClientSpaceEntity)ClientEntityFactory.Create(spaceType, spaceData);
            if (!IsEntryCurrent(sequence))
            {
                space.UnInitializeEntity();
                return;
            }
            _spaces.Add(space);

            // CurrentSpaceEntity 始终是最新逻辑状态，属性应用回调也能读取目标空间。
            var game = GameInstance.Instance;
            game.SetCurrentSpaceEntity(space);
            SpaceCmpt.EnterSpace(space, ownerData);
            if (!IsEntryCurrent(sequence))
            {
                return;
            }
            foreach (var previous in previousSpaces)
            {
                _spaces.Remove(previous);
                previous.UnInitializeEntity();
                if (!IsEntryCurrent(sequence))
                {
                    return;
                }
            }

            if (entityTypes.Length != entityData.Length)
            {
                throw new ArgumentException("Visible entity types and snapshots must have matching lengths.");
            }
            for (int index = 0; index < entityTypes.Length; index++)
            {
                var entity = ClientEntityFactory.Create(entityTypes[index], entityData[index]);
                if (!IsEntryCurrent(sequence))
                {
                    entity.UnInitializeEntity();
                    return;
                }
                space.Add(entity);
                if (!IsEntryCurrent(sequence))
                {
                    return;
                }
            }

            // 逻辑关系已完整建立，GameplaySystem 才能开始追赶表现；此处不加载资源。
            IsSpaceEntryComplete = true;
            game.NotifyCurrentSpaceChanged();
        }

        private bool IsEntryCurrent(long sequence)
        {
            return !_resettingSpace && sequence == SpaceEntrySequence && ReferenceEquals(GameInstance.Instance?.PlayerAvatar, this);
        }

        [ClientRpc]
        public void NotifySpaceEntityAppeared(Guid spaceId, string entityType, byte[] entityData)
        {
            var space = SpaceCmpt.Space;
            long sequence = SpaceEntrySequence;
            if (space != null && space.Guid == spaceId && IsEntryCurrent(sequence))
            {
                var entity = ClientEntityFactory.Create(entityType, entityData);
                if (!IsEntryCurrent(sequence) || !space.IsInitialized || !ReferenceEquals(SpaceCmpt.Space, space))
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
            // 服务器拒绝新请求不改变已确认的逻辑空间，不定义本地加载失败流程。
            DELogger.Error(error);
        }
    }
}
