using System;
using System.Collections.Generic;
using DE.Client.Entities;
using DE.Share.Data;
using DE.Share.DataFramework;
using Demo.Client.GameplaySystems.Camera;

namespace Demo.Client.GameplaySystems.SpaceScene.Loading
{
    public enum LoadingState
    {
        Created,
        Running,
        Completed,
        Interrupted,
    }

    /// <summary>一次完整的空间切换；保存旧新空间及成员快照，通过业务 DAG 清理旧实体并加载新表现。</summary>
    public sealed partial class LoadingInstance : IDisposable
    {
        private readonly SpaceSceneSystem _system;
        private readonly SpaceLoadingSubSystem _loadingSubSystem;
        private bool _disposed;

        internal LoadingInstance(SpaceLoadingSubSystem loadingSubSystem, ClientSpaceTransition transition)
        {
            _loadingSubSystem = loadingSubSystem;
            _system = loadingSubSystem.Owner;
            Transition = transition;
            _BuildGraph();
        }

        public ClientSpaceTransition Transition { get; }
        public ClientSpaceEntity OldSpace => Transition.OldSpace?.Space;
        public ClientSpaceEntity NewSpace => Transition.NewSpace.Space;
        public IReadOnlyList<ClientEntity> OldEntities => Transition.OldSpace?.Entities ?? Array.Empty<ClientEntity>();
        public IReadOnlyList<ClientEntity> NewEntities => Transition.NewSpace.Entities;
        public LoadingGraph Graph { get; } = new LoadingGraph();
        public LoadingState State { get; private set; }
        public bool CleanupFailed => Graph.CleanupFailed;
        public bool IsCurrent => !_disposed && State != LoadingState.Interrupted && _loadingSubSystem.IsCurrent(this);
        public float Progress => State == LoadingState.Completed ? 1 : Graph.Progress;

        private void _BuildGraph()
        {
            // 先声明阶段及其行为，成员节点的并发关系由独立方法组织。
            var openLoading = Graph.Add(
                name: "OpenLoadingAndBlockInput",
                stage: LoadingStage.OpenLoading,
                start: () => _loadingSubSystem.OpenLoading(this));

            var destroyOldEntities = Graph.Add(
                name: "DestroyOldEntities",
                stage: LoadingStage.DestroyOldEntities,
                start: () => _DestroyOldEntities(interrupting: false),
                onInterrupt: () => _DestroyOldEntities(interrupting: true));

            var destroyOldSpaces = Graph.Add(
                name: "DestroyOldSpaces",
                stage: LoadingStage.DestroyOldSpaces,
                start: () => _DestroyOldSpaces(interrupting: false),
                onInterrupt: () => _DestroyOldSpaces(interrupting: true));

            var loadScene = Graph.Add(
                name: "LoadNewScene",
                stage: LoadingStage.LoadScene,
                start: () => _system.SceneStreamingSubSystem.Load(NewSpace, Interrupt),
                isComplete: () => _system.SceneStreamingSubSystem.IsReady(NewSpace),
                onPrepare: _PrepareScene,
                onInterrupt: _ReleaseTargetScene);

            var loadEntities = _BuildEntityLoadingStage(loadScene);

            var checkContinuousSwitch = Graph.Add(
                name: "CheckContinuousSwitch",
                stage: LoadingStage.FinishLoading,
                start: _CheckContinuousSwitch);

            var closeLoading = Graph.Add(
                name: "CloseLoadingAndRestoreInput",
                stage: LoadingStage.FinishLoading,
                start: null,
                isComplete: () => _loadingSubSystem.FinishLoading(this));

            var cameraSystem = _system.GameInstance.GetGameSystem<CameraSystem>()
                ?? throw new InvalidOperationException("CameraSystem must be registered before SpaceSceneSystem.");
            var prepareCamera = Graph.Add(
                name: "PrepareSpaceCamera",
                stage: LoadingStage.FinishLoading,
                start: () => cameraSystem.PrepareSpaceCamera(Transition.PlayerAvatar),
                isComplete: () => IsCurrent && cameraSystem.IsPlayerCameraReady,
                onInterrupt: cameraSystem.ReleaseSpaceCamera);

            // 主干依赖：打开界面 → 旧成员 → 旧空间 → 场景 → 成员 → 连续切图检查 → 镜头就绪 → 交还控制权。
            destroyOldEntities.DependsOn(openLoading);
            destroyOldSpaces.DependsOn(destroyOldEntities);
            loadScene.DependsOn(destroyOldSpaces);
            loadEntities.DependsOn(loadScene);
            checkContinuousSwitch.DependsOn(loadEntities);
            prepareCamera.DependsOn(checkContinuousSwitch);
            closeLoading.DependsOn(prepareCamera);
        }

        private void _CheckContinuousSwitch()
        {
            if (!IsCurrent)
            {
                Interrupt();
            }
        }

        private void _ReleaseTargetScene()
        {
            _system.ReleaseSpaceScene(NewSpace);
        }

        public void Start()
        {
            if (State != LoadingState.Created || !IsCurrent)
            {
                return;
            }
            State = LoadingState.Running;
            _SubscribeSpace();
            Graph.Start();
            Tick();
        }

        public void Tick()
        {
            if (State != LoadingState.Running)
            {
                return;
            }
            if (Graph.IsInterrupted)
            {
                State = LoadingState.Interrupted;
                return;
            }
            if (!IsCurrent)
            {
                Interrupt();
                return;
            }
            Graph.Tick(() => IsCurrent);
            if (Graph.IsCompleted && IsCurrent)
            {
                State = LoadingState.Completed;
            }
        }

        private bool _CanDestroy(ClientSpaceSnapshot snapshot, bool interrupting)
        {
            return (interrupting || IsCurrent) && snapshot.Space.IsInitialized
                && !ReferenceEquals(snapshot.Space, Transition.PlayerAvatar.SpaceCmpt.Space)
                && !ReferenceEquals(snapshot.Space, _system.GameInstance?.CurrentSpaceEntity);
        }

        private void _DestroyOldEntities(bool interrupting)
        {
            foreach (var snapshot in Transition.PreviousSpaces)
            {
                foreach (var entity in snapshot.Entities)
                {
                    if (!_CanDestroy(snapshot, interrupting))
                    {
                        break;
                    }
                    // 本人模型保留到下一次异步加载成功；其他实体通过生命周期释放模型。
                    if (!ReferenceEquals(entity, Transition.PlayerAvatar))
                    {
                        snapshot.Space.Remove(entity.Guid);
                    }
                }
            }
        }

        private void _DestroyOldSpaces(bool interrupting)
        {
            foreach (var snapshot in Transition.PreviousSpaces)
            {
                if (!_CanDestroy(snapshot, interrupting))
                {
                    continue;
                }
                _system.ReleaseSpaceScene(snapshot.Space);
                Transition.PlayerAvatar.DestroyRetiredSpace(snapshot.Space);
            }
        }

        private void _PrepareScene()
        {
            var data = DataRuntime.GetTable<SpaceDataTable>().GetRow(DataTableKey.FromInt32(NewSpace.SpaceNo));
            if (string.IsNullOrWhiteSpace(data.ScenePrefabPath)
                || !data.ScenePrefabPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("SpaceData.ScenePrefabPath must specify a prefab for SpaceNo " + NewSpace.SpaceNo);
            }
            _system.SceneStreamingSubSystem.Prepare(NewSpace, data.ScenePrefabPath, () => IsCurrent);
        }

        public void Interrupt()
        {
            if (State == LoadingState.Completed)
            {
                _UnsubscribeSpace();
                return;
            }
            if (State == LoadingState.Interrupted)
            {
                return;
            }
            State = LoadingState.Interrupted;
            _UnsubscribeSpace();
            Graph.Interrupt();
            // 图向所有节点分发 OnInterrupt；旧实体销毁会驱动其组件完成资源清理。
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            Interrupt();
            if (CleanupFailed)
            {
                return;
            }
            _UnsubscribeSpace();
            _disposed = true;
        }
    }
}
