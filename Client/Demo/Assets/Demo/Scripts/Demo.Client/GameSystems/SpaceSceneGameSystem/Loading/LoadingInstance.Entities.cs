using System.Collections.Generic;
using DE.Client.Entities;
using Assets.Scripts.Demo.Client.Entities;
using DE.Share.DataFramework;
using Demo.Share.Data;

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

            // 初始成员并行加载；汇合节点同时检查加载期间新增的 AOI 成员。
            int index = 0;
            foreach (var entity in NewEntities)
            {
                var captured = entity;
                var loadEntity = Graph.Add(
                    name: "LoadEntity_" + index++ + "_" + entity.Guid,
                    stage: LoadingStage.LoadEntities,
                    start: () => EnsureEntity(captured),
                    isComplete: () => IsEntityReady(captured),
                    onPrepare: () => PrepareEntity(captured),
                    onInterrupt: () => captured.ModelCmpt?.Release(NewSpace));

                loadEntity.DependsOn(loadScene);
                allEntitiesReady.DependsOn(loadEntity);
            }
            return allEntitiesReady;
        }

        private void _SubscribeSpace()
        {
            NewSpace.EntityAdded += _OnEntityAdded;
            NewSpace.EntityRemoved += _OnEntityRemoved;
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
            NewSpace.EntityRemoved -= _OnEntityRemoved;
        }

        private static string ResolveEntityPrefabPath(ClientEntity entity)
        {
            var basicInfo = entity.GetComponent<ClientAvatarBasicInfoComponent>();
            if (basicInfo != null)
            {
                return DataRuntime.GetTable<CharacterDataTable>().GetRow(DataTableKey.FromInt32(basicInfo.CharacterID)).PrefabPath;
            }
            if (entity is ClientNpcEntity)
            {
                return DataRuntime.GetTable<CharacterDataTable>().GetRow(DataTableKey.FromInt32(CharacterIds.Merchant)).PrefabPath;
            }
            return null;
        }

        private bool _IsMember(ClientEntity entity)
        {
            return entity.IsInitialized && NewSpace.Entities.TryGetValue(entity.Guid, out var current) && ReferenceEquals(current, entity);
        }

        private void _OnEntityAdded(ClientEntity entity)
        {
            PrepareEntity(entity);
            if (IsCurrent && _system.StaticSceneStreamingSubSystem.IsReady(NewSpace))
            {
                EnsureEntity(entity);
            }
        }

        private void _OnEntityRemoved(ClientEntity entity)
        {
            if (IsCurrent)
            {
                entity.ModelCmpt?.Release(NewSpace);
            }
        }

        private void PrepareEntity(ClientEntity entity)
        {
            if (IsCurrent && _IsMember(entity))
            {
                entity.ModelCmpt?.Prepare(NewSpace, ResolveEntityPrefabPath(entity), () => IsCurrent);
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
            if (!IsCurrent || !_system.StaticSceneStreamingSubSystem.IsReady(NewSpace) || !_IsMember(entity))
            {
                return;
            }
            PrepareEntity(entity);
            if (!IsCurrent || !_IsMember(entity))
            {
                return;
            }
            entity.ModelCmpt?.Load(NewSpace);
            if (_showModels && IsCurrent)
            {
                entity.ModelCmpt?.Show(NewSpace);
            }
        }

        private bool IsEntityReady(ClientEntity entity)
        {
            return !_IsMember(entity) || entity.ModelCmpt == null || entity.ModelCmpt.IsReady(NewSpace);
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
                if (!IsCurrent)
                {
                    return false;
                }
                entity.ModelCmpt?.Show(NewSpace);
            }
            return IsCurrent && AreEntitiesReady();
        }

        internal static void ReleaseModels(ClientSpaceSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return;
            }
            foreach (var entity in snapshot.Entities)
            {
                entity.ModelCmpt?.Release(snapshot.Space);
            }
            // 初始快照后加入的 AOI 成员同样由自身组件释放，不维护额外的模型集合。
            foreach (var entity in new List<ClientEntity>(snapshot.Space.Entities.Values))
            {
                entity.ModelCmpt?.Release(snapshot.Space);
            }
        }
    }
}
