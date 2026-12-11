using System;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using DE.Client.Entities;

namespace Demo.Client.GameSystems.SpaceScene.Loading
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

        public SpaceSceneGameSystem Owner => (SpaceSceneGameSystem)GameSystem;
        public LoadingInstance ActiveLoading { get; private set; }
        public ClientSpaceEntity LoadedSpaceEntity { get; private set; }

        /// <summary>订阅完整逻辑入场和会话清理通知，准备驱动切图 DAG。</summary>
        public override void Initialize()
        {
            base.Initialize();
            _stopping = false;
            GameInstance.SpaceEntered += _OnSpaceEntered;
            GameInstance.CurrentSpaceChanged += _OnCurrentSpaceChanged;
            GameInstance.SessionEnding += _OnSessionEnding;
        }

        private void _OnSessionEnding()
        {
            // 先撤销回调许可；Dispose 和中断销毁钩子在应用主循环的完整清理中执行。
            _stopping = true;
            var view = _loadingView;
            _loadingView = null;
            UIManager.Instance?.CloseLoading(view);
            UIManager.Instance?.SetPlayerInputEnabled((uint)PlayerInputSource.SpaceLoading, true);
        }

        private void _OnSpaceEntered(ClientSpaceTransition transition)
        {
            if (_stopping || !ReferenceEquals(GameInstance.PlayerAvatar, transition.PlayerAvatar))
            {
                return;
            }
            _pending = transition;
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
            UIManager.Instance.SetPlayerInputEnabled((uint)PlayerInputSource.SpaceLoading, false);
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
            var ui = UIManager.Instance;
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
            if (!loading.IsCurrent || !loading.AreEntitiesReady() || !owner.StaticSceneStreamingSubSystem.Show(loading.NewSpace)
                || !loading.IsCurrent || !loading.AreEntitiesReady())
            {
                return false;
            }
            var view = _loadingView;
            _loadingView = null;
            UIManager.Instance.CloseLoading(view);
            if (loading.IsCurrent)
            {
                if (!loading.AreEntitiesReady())
                {
                    OpenLoading(loading);
                    return false;
                }
                LoadedSpaceEntity = loading.NewSpace;
                UIManager.Instance.SetPlayerInputEnabled((uint)PlayerInputSource.SpaceLoading, true);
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
            var ui = UIManager.Instance;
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
                GameInstance.SessionEnding -= _OnSessionEnding;
            }
            _Clear();
            base.UnInitialize();
        }
    }
}
