using System;
using System.Collections.Generic;
using DE.Client.Entities;
using Assets.Scripts.Demo.Client.Entities;

namespace Demo.Client.GameSystems.SpaceScene.Loading
{
    public sealed partial class LoadingInstance
    {
        private bool _subscribed;

        private LoadingNode _BuildEntityLoadingStage(LoadingNode loadScene)
        {
            var allEntitiesReady = Graph.Add(
                name: "LoadNewEntities",
                stage: LoadingStage.LoadEntities,
                start: null,
                isComplete: AreEntitiesReady);

            int index = 0;
            // 包括逻辑入场后、Loading 创建前新增的成员；之后的新增成员由 EntityAdded 发起加载。
            foreach (var entity in new List<ClientEntity>(NewSpace.Entities.Values))
            {
                var captured = entity;
                var loadEntity = Graph.Add(
                    name: "LoadEntity_" + index++ + "_" + entity.Guid,
                    stage: LoadingStage.LoadEntities,
                    start: null,
                    isComplete: () => IsEntityReady(captured),
                    onPrepare: () => LoadEntity(captured));
                loadEntity.DependsOn(loadScene);
                allEntitiesReady.DependsOn(loadEntity);
            }
            return allEntitiesReady;
        }

        private void _SubscribeSpace()
        {
            NewSpace.EntityAdded += LoadEntity;
            _subscribed = true;
        }

        private void _UnsubscribeSpace()
        {
            if (!_subscribed)
            {
                return;
            }
            _subscribed = false;
            NewSpace.EntityAdded -= LoadEntity;
        }

        private bool _IsMember(ClientEntity entity)
        {
            return entity.IsInitialized && NewSpace.Entities.TryGetValue(entity.Guid, out var current) && ReferenceEquals(current, entity);
        }

        private void LoadEntity(ClientEntity entity)
        {
            var model = entity.ModelCmpt;
            if (!IsCurrent || !_IsMember(entity) || model == null || model.LoadHandle != null)
            {
                return;
            }
            var prefabPath = entity.GetComponent<ClientAvatarBasicInfoComponent>()?.PrefabPath
                ?? entity.GetComponent<ClientNpcBasicInfoComponent>()?.PrefabPath;
            if (prefabPath != null)
            {
                model.LoadAsync(prefabPath);
            }
        }

        private bool IsEntityReady(ClientEntity entity)
        {
            if (!_IsMember(entity))
            {
                return true;
            }
            var model = entity.ModelCmpt;
            var handle = model?.LoadHandle;
            if (handle == null)
            {
                return true;
            }
            if (handle.IsReleased || !handle.IsDone)
            {
                return false;
            }
            if (!handle.IsSuccess)
            {
                throw new InvalidOperationException("Entity model asset must load successfully: " + handle.Error);
            }
            return model.IsLoaded && ReferenceEquals(model.ModelHandle, handle);
        }

        internal bool AreEntitiesReady()
        {
            if (!IsCurrent || !_system.StaticSceneStreamingSubSystem.IsReady(NewSpace))
            {
                return false;
            }
            foreach (var entity in NewSpace.Entities.Values)
            {
                if (!IsEntityReady(entity))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
