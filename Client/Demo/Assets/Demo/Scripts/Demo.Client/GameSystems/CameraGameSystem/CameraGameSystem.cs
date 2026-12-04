using System;
using Assets.Scripts.DE.Client.Framework;
using DE.Client.Entities;

namespace Demo.Client.GameSystems.Camera
{
    /// <summary>Demo 摄像机玩法：选择本人实体和跟随参数，并在切图 DAG 中交接镜头。</summary>
    public sealed class CameraGameSystem : GameSystem
    {
        private CameraSystem _cameraSystem;
        private ClientSpaceTransition _boundTransition;

        public CameraRig PlayerCamera { get; private set; }

        /// <summary>依赖 Application 摄像机模块创建本人镜头，先于空间加载系统订阅入场通知。</summary>
        public override void Initialize()
        {
            base.Initialize();
            _cameraSystem = CameraSystem.Instance ?? throw new InvalidOperationException("CameraSystem must initialize before CameraGameSystem.");
            var settings = CameraSettings.Default;
            settings.Distance = 10;
            settings.Pitch = 35;
            settings.FieldOfView = 50;
            PlayerCamera = _cameraSystem.CreateCamera("PlayerCamera", settings);
            GameInstance.SpaceEntered += _OnSpaceEntered;
            GameInstance.CurrentSpaceChanged += _OnCurrentSpaceChanged;
        }

        private void _OnSpaceEntered(ClientSpaceTransition transition)
        {
            // 最新逻辑已经建立，旧模型即将由 Loading 清理；先停止旧镜头跟随。
            _ReleasePlayerCamera();
        }

        private void _OnCurrentSpaceChanged(ClientSpaceEntity space)
        {
            if (space == null)
            {
                _ReleasePlayerCamera();
            }
        }

        /// <summary>模型就绪后绑定稳定的实体 Root；等待 LateUpdate 将镜头重置到新地图再完成 DAG 节点。</summary>
        public bool PrepareSpaceCamera(ClientSpaceTransition transition)
        {
            var player = transition.PlayerAvatar;
            var space = transition.NewSpace.Space;
            if (State != GameSystemState.Running || !ReferenceEquals(GameInstance.PlayerAvatar, player)
                || !ReferenceEquals(GameInstance.CurrentSpaceEntity, space) || !space.IsInitialized || !player.IsInitialized
                || !player.IsSpaceEntryComplete || player.SpaceEntrySequence != transition.Sequence
                || !ReferenceEquals(player.SpaceCmpt.Space, space) || player.Root == null || player.ModelCmpt?.IsReady(space) != true)
            {
                return false;
            }
            if (!ReferenceEquals(_boundTransition, transition))
            {
                _boundTransition = transition;
                PlayerCamera.SetTargets(player.Root.transform);
                _cameraSystem.ActivateCamera(PlayerCamera, 0);
            }
            return ReferenceEquals(_boundTransition, transition) && _cameraSystem.IsReady(PlayerCamera);
        }

        /// <summary>过期 DAG 只解除自己绑定的镜头，不能清除更晚入场的目标。</summary>
        public void ReleaseSpaceCamera(ClientSpaceTransition transition)
        {
            if (ReferenceEquals(_boundTransition, transition))
            {
                _ReleasePlayerCamera();
            }
        }

        private void _ReleasePlayerCamera()
        {
            _boundTransition = null;
            if (PlayerCamera != null)
            {
                _cameraSystem.DeactivateCamera(PlayerCamera);
                PlayerCamera.ClearTargets();
            }
        }

        /// <summary>解除玩法通知和本人目标，销毁本玩法镜头；Application 模块随后统一清理 Brain。</summary>
        public override void UnInitialize()
        {
            if (GameInstance != null)
            {
                GameInstance.SpaceEntered -= _OnSpaceEntered;
                GameInstance.CurrentSpaceChanged -= _OnCurrentSpaceChanged;
            }
            _ReleasePlayerCamera();
            if (PlayerCamera != null)
            {
                _cameraSystem.DestroyCamera(PlayerCamera);
                PlayerCamera = null;
            }
            _cameraSystem = null;
            base.UnInitialize();
        }
    }
}
