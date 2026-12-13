using System;
using System.Linq;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using DE.Client.Entities;
using DE.Share.Data;
using DE.Share.DataFramework;
using Demo.Client.GameplaySystems.Camera;

namespace Demo.Client.GameplaySystems.SpaceScene.Loading
{
    /// <summary>空间切图子系统：持有 pending、一次性 LoadingInstance、Loading UI 和输入限制。</summary>
    public sealed class SpaceLoadingSubSystem : GameSubsystem
    {
        private enum PlayerInputSource : uint
        {
            SpaceLoading = 0,
        }

        private ClientSpaceTransition _pending;
        private ILoadingView _loadingView;
        private bool _stopping;
        private CameraSystem _cameraSystem;
        private ClientPlayerAvatarEntity _teleportPlayer;

        public bool IsWaitingForTeleport => _teleportPlayer != null;
        public bool CanTeleport => !_stopping && !IsWaitingForTeleport && _pending == null
            && GameInstance?.PlayerAvatar?.IsSpaceEntryComplete == true && LoadedSpaceEntity != null
            && ReferenceEquals(LoadedSpaceEntity, GameInstance.CurrentSpaceEntity)
            && AuthModule.Instance?.IsAuthenticated == true && UIModule.Instance.CanPlayerInput;

        /// <summary>统一客户端传送入口；发出 RPC 后锁定操作，等待服务器入场通知再启动 Loading。</summary>
        public bool Teleport(int spaceNo)
        {
            if (!CanTeleport || spaceNo == GameInstance.CurrentSpaceEntity.SpaceNo
                || !DataRuntime.GetTable<SpaceDataTable>().GetRows().Any(row => row.Id.AsInt32() == spaceNo))
            {
                return false;
            }
            var player = GameInstance.PlayerAvatar;
            if (!player.CallServer("RequestTeleport", spaceNo))
            {
                return false;
            }
            _teleportPlayer = player;
            player.SpaceEnterFailed += _OnTeleportRejected;
            UIModule.Instance.SetPlayerInputEnabled((uint)PlayerInputSource.SpaceLoading, false);
            return true;
        }

        private void _StopWaitingForTeleport()
        {
            if (_teleportPlayer != null)
            {
                _teleportPlayer.SpaceEnterFailed -= _OnTeleportRejected;
                _teleportPlayer = null;
            }
        }

        private void _OnTeleportRejected(string error)
        {
            _StopWaitingForTeleport();
            UIModule.Instance.SetPlayerInputEnabled((uint)PlayerInputSource.SpaceLoading, true);
        }

        public SpaceSceneSystem Owner => (SpaceSceneSystem)GameplaySystem;
        public LoadingInstance ActiveLoading { get; private set; }
        public ClientSpaceEntity LoadedSpaceEntity { get; private set; }

        /// <summary>订阅完整逻辑入场和当前空间变化通知，准备驱动切图 DAG。</summary>
        public override void Initialize()
        {
            base.Initialize();
            _cameraSystem = GameInstance.GetGameSystem<CameraSystem>()
                ?? throw new InvalidOperationException("CameraSystem must be registered before SpaceSceneSystem.");
            _stopping = false;
            GameInstance.SpaceEntered += _OnSpaceEntered;
            GameInstance.CurrentSpaceChanged += _OnCurrentSpaceChanged;
        }

        private void _OnSpaceEntered(ClientSpaceTransition transition)
        {
            if (_stopping || !ReferenceEquals(GameInstance.PlayerAvatar, transition.PlayerAvatar))
            {
                return;
            }
            _pending = transition;
            // 等待锁直接交给 Loading，直到场景、成员和镜头全部就绪才解除。
            _StopWaitingForTeleport();
            _cameraSystem.Clear();
            ActiveLoading?.Interrupt();
            if (ActiveLoading?.CleanupFailed == true)
            {
                _stopping = true;
                return;
            }
            if (_stopping || !ReferenceEquals(_pending, transition)
                || !ReferenceEquals(GameInstance.PlayerAvatar, transition.PlayerAvatar)
                || !ReferenceEquals(GameInstance.CurrentSpaceEntity, transition.NewSpace.Space))
            {
                return;
            }
            LoadedSpaceEntity = null;
            UIModule.Instance.SetPlayerInputEnabled((uint)PlayerInputSource.SpaceLoading, false);
        }

        /// <summary>在所属系统的 Update 中启动最新目标、推进 DAG 并更新 Loading 进度。</summary>
        public override void Update()
        {
            if (ActiveLoading?.CleanupFailed == true)
            {
                _stopping = true;
            }
            if (_stopping)
            {
                return;
            }
            if (_pending != null)
            {
                var pending = _pending;
                _pending = null;
                var previous = ActiveLoading;
                ActiveLoading = null;
                previous?.Dispose();
                if (previous?.CleanupFailed == true)
                {
                    _stopping = true;
                    ActiveLoading = previous;
                    _pending ??= pending;
                    return;
                }
                if (_stopping || _pending != null || GameInstance == null
                    || !ReferenceEquals(GameInstance.PlayerAvatar, pending.PlayerAvatar)
                    || !ReferenceEquals(GameInstance.CurrentSpaceEntity, pending.NewSpace.Space))
                {
                    return;
                }
                var loading = new LoadingInstance(this, pending);
                ActiveLoading = loading;
                loading.Start();
            }
            var active = ActiveLoading;
            active?.Tick();
            if (active?.CleanupFailed == true)
            {
                _stopping = true;
                return;
            }
            if (active != null && active.IsCurrent)
            {
                _loadingView?.SetProgress(active.Progress);
            }
        }

        internal bool IsCurrent(LoadingInstance loading)
        {
            var transition = loading.Transition;
            return !_stopping && GameInstance != null && ReferenceEquals(ActiveLoading, loading) && _pending == null
                && ReferenceEquals(GameInstance.PlayerAvatar, transition.PlayerAvatar)
                && ReferenceEquals(GameInstance.CurrentSpaceEntity, transition.NewSpace.Space)
                && transition.NewSpace.Space.IsInitialized && transition.PlayerAvatar.IsSpaceEntryComplete
                && ReferenceEquals(transition.PlayerAvatar.SpaceCmpt.Space, transition.NewSpace.Space);
        }

        internal void OpenLoading(LoadingInstance loading)
        {
            var ui = UIModule.Instance;
            ui.SetPlayerInputEnabled((uint)PlayerInputSource.SpaceLoading, false);
            if (!loading.IsCurrent)
            {
                return;
            }
            if (_loadingView == null)
            {
                var view = ui.ShowLoading(new LoadingRequest("Demo/Asb/UI/Loading/Loading.prefab", loading.NewSpace.SpaceNo));
                if (view == null)
                {
                    loading.Interrupt();
                    return;
                }
                if (!loading.IsCurrent)
                {
                    ui.CloseLoading(view);
                    return;
                }
                _loadingView = view;
            }
            _loadingView.Show(loading.NewSpace.SpaceNo);
            if (loading.IsCurrent)
            {
                _loadingView.SetProgress(0);
            }
        }

        internal bool FinishLoading(LoadingInstance loading)
        {
            var owner = Owner;
            if (!loading.IsCurrent || !loading.AreEntitiesReady() || !owner.SceneStreamingSubSystem.Show(loading.NewSpace)
                || !loading.IsCurrent || !loading.AreEntitiesReady())
            {
                return false;
            }
            var view = _loadingView;
            _loadingView = null;
            UIModule.Instance.CloseLoading(view);
            if (loading.IsCurrent)
            {
                if (!loading.AreEntitiesReady())
                {
                    OpenLoading(loading);
                    return false;
                }
                LoadedSpaceEntity = loading.NewSpace;
                UIModule.Instance.SetPlayerInputEnabled((uint)PlayerInputSource.SpaceLoading, true);
            }
            return loading.IsCurrent;
        }

        private void _OnCurrentSpaceChanged(ClientSpaceEntity space)
        {
            if (space == null)
            {
                _Clear();
            }
        }

        private void _Clear()
        {
            _StopWaitingForTeleport();
            _cameraSystem?.Clear();
            var owner = Owner;
            var pending = _pending;
            _pending = null;
            var active = ActiveLoading;
            ActiveLoading = null;
            active?.Dispose();
            if (active?.CleanupFailed == true)
            {
                _stopping = true;
                ActiveLoading = active;
                _pending ??= pending;
                throw new InvalidOperationException("Cannot finish space cleanup after loading interruption cleanup failed.");
            }
            LoadedSpaceEntity = null;
            owner?.ClearSpaceScenes();
            var view = _loadingView;
            _loadingView = null;
            var ui = UIModule.Instance;
            if (ui != null && owner != null)
            {
                ui.CloseLoading(view);
                if (_pending == null && (_stopping || owner.GameInstance?.CurrentSpaceEntity == null))
                {
                    ui.SetPlayerInputEnabled((uint)PlayerInputSource.SpaceLoading, true);
                }
            }
        }

        /// <summary>取消逻辑入场订阅，中断 DAG，释放本子系统的 UI、输入限制和空间资源。</summary>
        public override void UnInitialize()
        {
            _stopping = true;
            if (GameInstance != null)
            {
                GameInstance.SpaceEntered -= _OnSpaceEntered;
                GameInstance.CurrentSpaceChanged -= _OnCurrentSpaceChanged;
            }
            _Clear();
            _cameraSystem = null;
            base.UnInitialize();
        }
    }
}
