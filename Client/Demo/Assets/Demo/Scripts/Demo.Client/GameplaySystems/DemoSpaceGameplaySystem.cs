using System;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using DE.Client.Entities;
using DE.Share.Data;
using DE.Share.DataFramework;
using UnityEngine;

namespace Demo.Client.GameplaySystems
{
    /// <summary>根据已确认的逻辑空间维护 Demo 地图、Loading 和输入限制，异步保证表现追赶最新状态。</summary>
    public sealed class DemoSpaceGameplaySystem : GameplaySystem
    {
        private enum PlayerInputSource : uint
        {
            SpaceLoading = 0,
        }

        private ClientPlayerAvatarEntity _targetPlayer;
        private ClientSpaceEntity _targetSpace;
        private long _targetSequence;
        private ILoadingView _loadingView;
        private bool _stopping;

        public LoadingInstance ActiveLoading { get; private set; }
        public ClientSpaceEntity PresentedSpaceEntity { get; private set; }

        /// <summary>订阅逻辑入场完成通知；只在 Update 中发起表现加载。</summary>
        public override void Initialize()
        {
            base.Initialize();
            _stopping = false;
            GameInstance.CurrentSpaceChanged += _OnCurrentSpaceChanged;
        }

        public override void Update()
        {
            if (_stopping)
            {
                return;
            }
            var player = GameInstance.PlayerAvatar;
            var space = GameInstance.CurrentSpaceEntity;
            if (player != null && space != null && !player.IsSpaceEntryComplete)
            {
                _ReleasePresentation();
                return;
            }
            long sequence = player?.SpaceEntrySequence ?? 0;
            if (!ReferenceEquals(_targetPlayer, player) || !ReferenceEquals(_targetSpace, space) || _targetSequence != sequence)
            {
                _ReleasePresentation();
                if (!_IsTargetCurrent(player, space, sequence))
                {
                    return;
                }
                _targetPlayer = player;
                _targetSpace = space;
                _targetSequence = sequence;
                if (player == null || space == null)
                {
                    _CloseLoadingView();
                    return;
                }
                _StartLoading(player, space, sequence);
            }

            var loading = ActiveLoading;
            if (loading != null && loading.IsCurrent)
            {
                _loadingView?.SetProgress(loading.Progress);
            }
        }

        private void _OnCurrentSpaceChanged(ClientSpaceEntity space)
        {
            // 逻辑处理已结束，立即撤销旧表现；同一帧多次入场由 Update 合并为最新目标。
            if (!_stopping && (!ReferenceEquals(_targetSpace, GameInstance.CurrentSpaceEntity)
                || !ReferenceEquals(_targetPlayer, GameInstance.PlayerAvatar)
                || _targetSequence != (GameInstance.PlayerAvatar?.SpaceEntrySequence ?? 0)))
            {
                _ReleasePresentation();
            }
        }

        private void _StartLoading(ClientPlayerAvatarEntity player, ClientSpaceEntity space, long sequence)
        {
            LoadingInstance loading = null;
            loading = new LoadingInstance("Presentation",
                () => ReferenceEquals(ActiveLoading, loading) && _IsTargetCurrent(player, space, sequence), space.Root.transform);
            ActiveLoading = loading;
            loading.Start(instance => _LoadMap(instance, space.SpaceNo));
        }

        private bool _IsTargetCurrent(ClientPlayerAvatarEntity player, ClientSpaceEntity space, long sequence)
        {
            return !_stopping && GameInstance != null && ReferenceEquals(GameInstance.PlayerAvatar, player)
                && ReferenceEquals(GameInstance.CurrentSpaceEntity, space)
                && (player == null || space == null || (space.IsInitialized && player.IsSpaceEntryComplete
                    && player.SpaceEntrySequence == sequence && ReferenceEquals(player.SpaceCmpt.Space, space)));
        }

        private void _LoadMap(LoadingInstance loading, int spaceNo)
        {
            var spaceData = DataRuntime.GetTable<SpaceDataTable>().GetRow(DataTableKey.FromInt32(spaceNo));
            string scenePrefabPath = spaceData.ScenePrefabPath;
            if (string.IsNullOrWhiteSpace(scenePrefabPath) || !scenePrefabPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("SpaceData.ScenePrefabPath must specify a scene prefab for SpaceNo " + spaceNo);
            }
            var ui = UIManager.Instance;
            ui.SetPlayerInputEnabled((uint)PlayerInputSource.SpaceLoading, false);
            if (!loading.IsCurrent)
            {
                return;
            }
            if (_loadingView == null)
            {
                var view = ui.ShowLoading(new LoadingRequest("Demo/Asb/UI/Loading/Loading.prefab", spaceNo));
                if (!loading.IsCurrent)
                {
                    ui.CloseLoading(view);
                    return;
                }
                _loadingView = view;
            }
            _loadingView.Show(spaceNo);
            if (!loading.IsCurrent)
            {
                return;
            }
            loading.LoadAssetAsync<GameObject>(scenePrefabPath, prefab =>
            {
                loading.InstantiatePrefab(prefab);
                if (!loading.Complete())
                {
                    return;
                }
                PresentedSpaceEntity = _targetSpace;
                var view = _loadingView;
                _loadingView = null;
                ui.CloseLoading(view);
                if (loading.IsCurrent)
                {
                    ui.SetPlayerInputEnabled((uint)PlayerInputSource.SpaceLoading, true);
                }
            });
        }

        private void _ReleasePresentation()
        {
            var loading = ActiveLoading;
            ActiveLoading = null;
            PresentedSpaceEntity = null;
            loading?.Interrupt();
            loading?.Dispose();
        }

        private void _CloseLoadingView()
        {
            var view = _loadingView;
            _loadingView = null;
            var ui = UIManager.Instance;
            if (ui != null)
            {
                ui.CloseLoading(view);
                if (_stopping || (GameInstance != null && GameInstance.CurrentSpaceEntity == null))
                {
                    ui.SetPlayerInputEnabled((uint)PlayerInputSource.SpaceLoading, true);
                }
            }
        }

        /// <summary>先撤销状态订阅和异步提交资格，再释放所有表现、Loading 及自身输入限制。</summary>
        public override void UnInitialize()
        {
            _stopping = true;
            GameInstance.CurrentSpaceChanged -= _OnCurrentSpaceChanged;
            _ReleasePresentation();
            _CloseLoadingView();
            _targetPlayer = null;
            _targetSpace = null;
            base.UnInitialize();
        }
    }
}
