using Assets.Scripts.DE.Client.Framework;
using DE.Client.Entities;
using Demo.Client.GameplaySystems.Input;
using UnityEngine;

namespace Demo.Client.GameplaySystems.Camera
{
    /// <summary>Demo 摄像机玩法：处理镜头旋转和缩放输入，选择本人跟随参数，并在切图 DAG 中交接镜头。</summary>
    public sealed class CameraSystem : GameplaySystem
    {
        /// <summary>由 Application 提前初始化的摄像机模块，负责镜头资源和最终输出。</summary>
        private CameraModule _cameraModule;
        /// <summary>先于本系统更新的玩法输入系统，统一提供动作和输入许可。</summary>
        private InputSystem _input;

        /// <summary>本系统创建和销毁的本人镜头；空间加载完成后绑定实体 Root。</summary>
        public CameraRig PlayerCamera { get; private set; }
        /// <summary>本人镜头已在 LateUpdate 完成输出准备，供 Loading 节点判断是否可以交还控制权。</summary>
        public bool IsPlayerCameraReady => _cameraModule.IsReady(PlayerCamera);
        /// <summary>每像素鼠标位移对应的角度，不乘 deltaTime。</summary>
        public float MouseSensitivity { get; set; } = 0.3f;
        /// <summary>右摇杆满幅时每秒旋转角度，按 deltaTime 积分。</summary>
        public float StickLookSpeed { get; set; } = 180;
        /// <summary>每单位原始滚轮 Y 输入对应的距离变化；Windows 一格通常为 120 单位。</summary>
        public float ZoomSensitivity { get; set; } = 2f / 120f;

        /// <summary>依赖 Application 摄像机模块创建本人镜头，先于空间加载系统订阅入场通知。</summary>
        public override void Initialize()
        {
            base.Initialize();
            _cameraModule = CameraModule.Instance;
            _input = GameInstance.GetGameSystem<InputSystem>();
            var settings = CameraSettings.Default;
            settings.Distance = 10;
            settings.Pitch = 35;
            settings.FieldOfView = 50;
            settings.MinDistance = 2;
            settings.MaxDistance = 15;
            // 本人交互镜头即时保持屏幕构图，移动平滑由位置阻尼负责。
            settings.RotationDamping = Vector2.zero;
            PlayerCamera = _cameraModule.CreateCamera("PlayerCamera", settings);
            GameInstance.SpaceEntered += _OnSpaceEntered;
            GameInstance.CurrentSpaceChanged += _OnCurrentSpaceChanged;
        }

        /// <summary>先于本人 Movement 消费本帧镜头输入，供移动计算读取更新后的同一份控制角。</summary>
        public override void Update()
        {
            base.Update();
            if (!_input.CanReadInput)
            {
                _input.SetMouseLookEnabled(false);
                return;
            }
            _UpdateMouseLook();
            _UpdateStickLook();
            _UpdateCameraZoom();
        }

        /// <summary>按住 LookHold 时消费鼠标位移；释放或取消时交还鼠标，捕获首帧丢弃旧位移。</summary>
        private void _UpdateMouseLook()
        {
            if (!_input.LookHeld || _input.CancelPressedThisFrame)
            {
                _input.SetMouseLookEnabled(false);
                return;
            }
            if (_input.LookPressedThisFrame)
            {
                _input.SetMouseLookEnabled(true);
                // 刚锁定指针时丢弃旧位置的位移，避免捕获瞬间跳转。
                return;
            }
            if (_input.IsMouseLookEnabled)
            {
                var delta = _input.MouseLookDelta;
                RotatePlayerCamera(delta.x * MouseSensitivity, -delta.y * MouseSensitivity);
            }
        }

        /// <summary>将滚轮 Y 增量换算成镜头距离，正向滚动时拉近镜头。</summary>
        private void _UpdateCameraZoom()
        {
            var scroll = _input.ScrollDelta;
            if (scroll.y != 0)
            {
                ZoomPlayerCamera(-scroll.y * ZoomSensitivity);
            }
        }

        /// <summary>将摇杆方向和幅度换算成本帧旋转角度，不依赖鼠标捕获。</summary>
        private void _UpdateStickLook()
        {
            var stick = _input.StickLook;
            float angle = StickLookSpeed * Time.deltaTime;
            RotatePlayerCamera(stick.x * angle, -stick.y * angle);
        }

        /// <summary>新逻辑入场后立即停止旧镜头跟随，等待新流程完成模型加载。</summary>
        /// <param name="transition">本次逻辑入场通知；镜头在后续 PrepareSpaceCamera 中绑定。</param>
        private void _OnSpaceEntered(ClientSpaceTransition transition)
        {
            ReleaseSpaceCamera();
        }

        /// <summary>当前空间被移除时停止镜头跟随；新空间的绑定由切图流程驱动。</summary>
        /// <param name="space">最新逻辑空间；null 表示已离开当前空间。</param>
        private void _OnCurrentSpaceChanged(ClientSpaceEntity space)
        {
            if (space == null)
            {
                ReleaseSpaceCamera();
            }
        }

        /// <summary>模型就绪后绑定实体 Root 并激活本人镜头；每次切图由 Loading 节点开始动作调用一次。</summary>
        /// <param name="player">已完成逻辑入场和模型加载的本人实体；调用方随后等待 IsPlayerCameraReady 再恢复输入。</param>
        public void PrepareSpaceCamera(ClientPlayerAvatarEntity player)
        {
            var settings = PlayerCamera.Settings;
            settings.Yaw = player.Root.transform.eulerAngles.y;
            PlayerCamera.ApplySettings(settings);
            PlayerCamera.SetTargets(player.Root.transform);
            _cameraModule.ActivateCamera(PlayerCamera, 0);
        }

        /// <summary>旋转已初始化的本人镜头；输入消费方统一检查许可，俯仰范围由 CameraRig 限制。</summary>
        /// <param name="yawDelta">水平旋转角度增量，单位为度。</param>
        /// <param name="pitchDelta">俯仰角度增量，单位为度；正数抬高镜头轨道。</param>
        public void RotatePlayerCamera(float yawDelta, float pitchDelta = 0)
        {
            PlayerCamera.Rotate(yawDelta, pitchDelta);
        }

        /// <summary>缩放已初始化的本人镜头；输入消费方统一检查许可，距离范围由 CameraRig 限制。</summary>
        /// <param name="distanceDelta">镜头距离增量，单位为空间单位；正数拉远，负数拉近。</param>
        public void ZoomPlayerCamera(float distanceDelta)
        {
            PlayerCamera.Zoom(distanceDelta);
        }

        /// <summary>释放鼠标捕获、停用本人镜头并清除跟随目标；调用顺序由切图流程保证，允许部分初始化清理。</summary>
        public void ReleaseSpaceCamera()
        {
            _input?.SetMouseLookEnabled(false);
            if (PlayerCamera != null)
            {
                _cameraModule.DeactivateCamera(PlayerCamera);
                PlayerCamera.ClearTargets();
            }
        }

        /// <summary>解除玩法通知和本人目标，销毁已创建的镜头；允许部分初始化，Application 模块随后清理 Brain。</summary>
        public override void UnInitialize()
        {
            GameInstance.SpaceEntered -= _OnSpaceEntered;
            GameInstance.CurrentSpaceChanged -= _OnCurrentSpaceChanged;
            ReleaseSpaceCamera();
            if (PlayerCamera != null)
            {
                _cameraModule.DestroyCamera(PlayerCamera);
                PlayerCamera = null;
            }
            _cameraModule = null;
            _input = null;
            base.UnInitialize();
        }
    }
}
