using System;
using Assets.Scripts.DE.Client.Framework;
using DE.Client.Entities;
using Demo.Client.GameSystems.PlayerInput;
using UnityEngine;

namespace Demo.Client.GameSystems.Camera
{
    /// <summary>Demo 摄像机玩法：处理镜头旋转和缩放输入，选择本人跟随参数，并在切图 DAG 中交接镜头。</summary>
    public sealed class CameraGameSystem : GameSystem
    {
        private CameraSystem _cameraSystem;
        private PlayerInputGameSystem _input;
        private ClientSpaceTransition _boundTransition;

        public CameraRig PlayerCamera { get; private set; }
        /// <summary>每单位 Mouse X / Y 输入对应的角度，不乘 deltaTime。</summary>
        public float MouseSensitivity { get; set; } = 3;
        /// <summary>每单位滚轮 Y 输入对应的镜头距离变化，不乘 deltaTime。</summary>
        public float ZoomSensitivity { get; set; } = 2;

        /// <summary>依赖 Application 摄像机模块创建本人镜头，先于空间加载系统订阅入场通知。</summary>
        public override void Initialize()
        {
            base.Initialize();
            _cameraSystem = CameraSystem.Instance ?? throw new InvalidOperationException("CameraSystem must initialize before CameraGameSystem.");
            _input = GameInstance.GetGameSystem<PlayerInputGameSystem>()
                ?? throw new InvalidOperationException("PlayerInputGameSystem must initialize before CameraGameSystem.");
            var settings = CameraSettings.Default;
            settings.Distance = 10;
            settings.Pitch = 35;
            settings.FieldOfView = 50;
            settings.MinDistance = 2;
            settings.MaxDistance = 15;
            // 本人交互镜头即时保持屏幕构图，移动平滑由位置阻尼负责。
            settings.RotationDamping = Vector2.zero;
            PlayerCamera = _cameraSystem.CreateCamera("PlayerCamera", settings);
            GameInstance.SpaceEntered += _OnSpaceEntered;
            GameInstance.CurrentSpaceChanged += _OnCurrentSpaceChanged;
        }

        /// <summary>先于本人 Movement 消费本帧镜头输入，供移动计算读取更新后的同一份控制角。</summary>
        public override void Update()
        {
            base.Update();
            if (!_CanReadCameraInput())
            {
                _input?.SetMouseLookEnabled(false);
                return;
            }
            _UpdateMouseLook();
            _UpdateCameraZoom();
        }

        private bool _CanReadCameraInput()
        {
            var player = GameInstance?.PlayerAvatar;
            var space = GameInstance?.CurrentSpaceEntity;
            return State == GameSystemState.Running && _input?.CanReadInput == true && _boundTransition != null
                && player != null && player.IsInitialized && player.IsSpaceEntryComplete && player.Root != null
                && ReferenceEquals(_boundTransition.PlayerAvatar, player)
                && ReferenceEquals(_boundTransition.NewSpace.Space, space) && ReferenceEquals(player.SpaceCmpt.Space, space)
                && ReferenceEquals(_cameraSystem.ActiveCamera, PlayerCamera)
                && _cameraSystem.IsReady(PlayerCamera);
        }

        private void _UpdateMouseLook()
        {
            if (!_input.GetKey(KeyCode.Mouse1) || _input.GetKeyDown(KeyCode.Escape))
            {
                _input.SetMouseLookEnabled(false);
                return;
            }
            if (_input.GetKeyDown(KeyCode.Mouse1))
            {
                _input.SetMouseLookEnabled(true);
                // 刚锁定指针时丢弃旧位置的位移，避免捕获瞬间跳转。
                return;
            }
            if (_input.IsMouseLookEnabled && _input.TryGetMouseDelta(out var delta))
            {
                RotatePlayerCamera(delta.x * MouseSensitivity, -delta.y * MouseSensitivity);
            }
        }

        private void _UpdateCameraZoom()
        {
            if (_input.TryGetMouseScrollDelta(out var scroll) && scroll.y != 0)
            {
                ZoomPlayerCamera(-scroll.y * ZoomSensitivity);
            }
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
                || !player.IsSpaceEntryComplete
                || !ReferenceEquals(player.SpaceCmpt.Space, space) || player.Root == null)
            {
                return false;
            }
            if (!ReferenceEquals(_boundTransition, transition))
            {
                _boundTransition = transition;
                var settings = PlayerCamera.Settings;
                settings.Yaw = player.Root.transform.eulerAngles.y;
                PlayerCamera.ApplySettings(settings);
                PlayerCamera.SetTargets(player.Root.transform);
                _cameraSystem.ActivateCamera(PlayerCamera, 0);
            }
            return ReferenceEquals(_boundTransition, transition) && _cameraSystem.IsReady(PlayerCamera);
        }

        /// <summary>鼠标旋转镜头轨道，俯仰由 CameraSettings 限制；角色转身不改变镜头控制角。</summary>
        public void RotatePlayerCamera(float yawDelta, float pitchDelta = 0)
        {
            if (State == GameSystemState.Running && _boundTransition != null
                && ReferenceEquals(_cameraSystem.ActiveCamera, PlayerCamera))
            {
                PlayerCamera.Rotate(yawDelta, pitchDelta);
            }
        }

        /// <summary>正数拉远、负数拉近；距离统一由 CameraRig 限制在 MinDistance / MaxDistance 内。</summary>
        public void ZoomPlayerCamera(float distanceDelta)
        {
            if (State == GameSystemState.Running && _boundTransition != null
                && ReferenceEquals(_cameraSystem.ActiveCamera, PlayerCamera))
            {
                PlayerCamera.Zoom(distanceDelta);
            }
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
            _input?.SetMouseLookEnabled(false);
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
            _input = null;
            base.UnInitialize();
        }
    }
}
