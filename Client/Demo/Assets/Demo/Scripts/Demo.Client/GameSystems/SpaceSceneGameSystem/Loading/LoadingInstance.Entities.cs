using System;
using System.Collections.Generic;
using DE.Client.Entities;
using Assets.Scripts.Demo.Client.Entities;

namespace Demo.Client.GameSystems.SpaceScene.Loading
{
    public sealed partial class LoadingInstance
    {
        private bool _subscribed;
        private bool _showModels;

        private LoadingNode _BuildEntityLoadingStage(LoadingNode loadScene)
        {
            var allEntitiesReady = Graph.Add(
                name: "LoadNewEntities",
                stage: LoadingStage.LoadEntities,
                start: EnsureEntities,
                isComplete: AreEntitiesReady,
                onPrepare: PrepareEntities);

            int index = 0;
            foreach (var entity in NewEntities)
            {
                var captured = entity;
                var loadEntity = Graph.Add(
                    name: "LoadEntity_" + index++ + "_" + entity.Guid,
                    stage: LoadingStage.LoadEntities,
                    start: () => EnsureEntity(captured),
                    isComplete: () => IsEntityReady(captured),
                    onPrepare: () => PrepareEntity(captured));
                loadEntity.DependsOn(loadScene);
                allEntitiesReady.DependsOn(loadEntity);
            }
            return allEntitiesReady;
        }

        private void _SubscribeSpace()
        {
            NewSpace.EntityAdded += _OnEntityAdded;
            _subscribed = true;
        }

        private void _UnsubscribeSpace()
        {
            if (!_subscribed)
            {
                return;
            }
            _subscribed = false;
            NewSpace.EntityAdded -= _OnEntityAdded;
        }

        private bool _IsMember(ClientEntity entity)
        {
            return entity.IsInitialized && NewSpace.Entities.TryGetValue(entity.Guid, out var current) && ReferenceEquals(current, entity);
        }

        private void _OnEntityAdded(ClientEntity entity)
        {
            PrepareEntity(entity);
            var model = entity.ModelCmpt;
            var handle = model?.LoadHandle;
            if (!IsCurrent || !_IsMember(entity) || handle == null)
            {
                return;
            }
            // 只订阅当前组件句柄，不在 Loading 中维护另一份模型或请求集合。
            handle.RegisterCompleted(completed =>
            {
                if (IsCurrent && _showModels && _IsMember(entity) && ReferenceEquals(model.LoadHandle, completed)
                    && IsEntityReady(entity))
                {
                    model.Root?.SetActive(true);
                }
            });
        }

        private void PrepareEntity(ClientEntity entity)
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

        private void PrepareEntities()
        {
            foreach (var entity in new List<ClientEntity>(NewSpace.Entities.Values))
            {
                PrepareEntity(entity);
            }
        }

        private void EnsureEntity(ClientEntity entity)
        {
            if (IsCurrent && _showModels && _IsMember(entity) && _system.StaticSceneStreamingSubSystem.IsReady(NewSpace)
                && IsEntityReady(entity))
            {
                entity.ModelCmpt?.Root?.SetActive(true);
            }
        }

        private bool IsEntityReady(ClientEntity entity)
        {
            if (!_IsMember(entity))
            {
                return true;
            }
            var handle = entity.ModelCmpt?.LoadHandle;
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
            return entity.ModelCmpt.IsLoaded;
        }

        private void EnsureEntities()
        {
            foreach (var entity in new List<ClientEntity>(NewSpace.Entities.Values))
            {
                EnsureEntity(entity);
            }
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

        internal bool ShowEntities()
        {
            _showModels = true;
            foreach (var entity in new List<ClientEntity>(NewSpace.Entities.Values))
            {
                if (!IsCurrent || !IsEntityReady(entity))
                {
                    return false;
                }
                entity.ModelCmpt?.Root?.SetActive(true);
            }
            return IsCurrent && AreEntitiesReady();
        }
    }
}
