using Assets.Scripts.DE.Client.Framework;
using Demo.Client.GameplaySystems.Input;
using Unity.Cinemachine;
using UnityEngine;

namespace Demo.Client.GameplaySystems.Camera
{
    /// <summary>玩家控制镜头模式；保留现有轨道旋转、缩放和鼠标捕获表现。</summary>
    public sealed class PlayerFirstPersonCamera : CameraStackItem
    {
        private InputSystem _input;
        private readonly Transform _target;

        /// <summary>由业务指定跟随目标；模式不订阅实体或空间事件。</summary>
        public PlayerFirstPersonCamera(Transform target)
        {
            if (target == null)
            {
                throw new global::System.ArgumentNullException(nameof(target));
            }
            _target = target;
        }

        /// <summary>每像素鼠标位移对应的角度，不乘 deltaTime。</summary>
        public float MouseSensitivity { get; set; } = 0.3f;
        /// <summary>右摇杆满幅时每秒旋转角度，按 deltaTime 积分。</summary>
        public float StickLookSpeed { get; set; } = 180;
        /// <summary>每单位原始滚轮 Y 输入对应的距离变化；Windows 一格通常为 120 单位。</summary>
        public float ZoomSensitivity { get; set; } = 2f / 120f;

        /// <summary>取得输入系统并通过 Application 摄像机模块创建本人镜头。</summary>
        public override void OnInitialize()
        {
            base.OnInitialize();
            _input = System.GameInstance.GetGameSystem<InputSystem>();
            var settings = CameraSettings.Default;
            settings.Distance = 10;
            settings.Pitch = 35;
            settings.FieldOfView = 50;
            settings.MinDistance = 2;
            settings.MaxDistance = 15;
            settings.Yaw = _target.eulerAngles.y;
            // 本人交互镜头即时保持屏幕构图，移动平滑由位置阻尼负责。
            settings.RotationDamping = Vector2.zero;
            Camera = CameraModule.CreateCamera(nameof(PlayerFirstPersonCamera), settings);
            Camera.SetTargets(_target);
            _ConfigureDeoccluder(settings.TargetOffset.y);
        }

        // 仅修正虚拟相机的输出位置，保留玩家的轨道角度和滚轮设定距离。
        private void _ConfigureDeoccluder(float targetHeight)
        {
            var deoccluder = Camera.VirtualCamera.gameObject.AddComponent<CinemachineDeoccluder>();
            deoccluder.CollideAgainst = LayerMask.GetMask("SceneCollider", "CameraCollider");
            deoccluder.MinimumDistanceFromTarget = 0.5f;
            deoccluder.AvoidObstacles = new CinemachineDeoccluder.ObstacleAvoidance
            {
                Enabled = true,
                Strategy = CinemachineDeoccluder.ObstacleAvoidance.ResolutionStrategy.PullCameraForward,
                UseFollowTarget = new CinemachineDeoccluder.ObstacleAvoidance.FollowTargetSettings
                {
                    Enabled = true,
                    YOffset = targetHeight
                },
                CameraRadius = 0.3f,
                DistanceLimit = 0,
                MaximumEffort = 4,
                MinimumOcclusionTime = 0,
                SmoothingTime = 0.1f,
                DampingWhenOccluded = 0,
                Damping = 0.4f
            };
        }

        /// <summary>先于本人 Movement 消费本帧镜头输入，供移动计算读取更新后的同一份控制角。</summary>
        public override void OnUpdate()
        {
            base.OnUpdate();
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
                RotateCamera(delta.x * MouseSensitivity, -delta.y * MouseSensitivity);
            }
        }

        /// <summary>将滚轮 Y 增量换算成镜头距离，正向滚动时拉近镜头。</summary>
        private void _UpdateCameraZoom()
        {
            var scroll = _input.ScrollDelta;
            if (scroll.y != 0)
            {
                ZoomCamera(-scroll.y * ZoomSensitivity);
            }
        }

        /// <summary>将摇杆方向和幅度换算成本帧旋转角度，不依赖鼠标捕获。</summary>
        private void _UpdateStickLook()
        {
            var stick = _input.StickLook;
            float angle = StickLookSpeed * Time.deltaTime;
            RotateCamera(stick.x * angle, -stick.y * angle);
        }

        /// <summary>失去控制时释放鼠标捕获；保留镜头供过渡使用。</summary>
        public override void OnDeactivated()
        {
            _input?.SetMouseLookEnabled(false);
            base.OnDeactivated();
        }

        /// <summary>旋转已初始化的本人镜头；输入消费方统一检查许可，俯仰范围由 CameraRig 限制。</summary>
        /// <param name="yawDelta">水平旋转角度增量，单位为度。</param>
        /// <param name="pitchDelta">俯仰角度增量，单位为度；正数抬高镜头轨道。</param>
        public void RotateCamera(float yawDelta, float pitchDelta = 0)
        {
            Camera.Rotate(yawDelta, pitchDelta);
        }

        /// <summary>缩放已初始化的本人镜头；输入消费方统一检查许可，距离范围由 CameraRig 限制。</summary>
        /// <param name="distanceDelta">镜头距离增量，单位为空间单位；正数拉远，负数拉近。</param>
        public void ZoomCamera(float distanceDelta)
        {
            Camera.Zoom(distanceDelta);
        }

        /// <summary>出栈过渡完成后销毁模式镜头并解除输入引用；允许部分初始化。</summary>
        public override void OnUnInitialize()
        {
            _input = null;
            base.OnUnInitialize();
        }
    }
}
