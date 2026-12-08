using System;
using Unity.Cinemachine;
using Unity.Cinemachine.TargetTracking;
using UnityEngine;

namespace Assets.Scripts.DE.Client.Framework
{
    /// <summary>由 CameraSystem 持有的镜头；封装跟随、观察、轨道旋转、缩放和固定机位。</summary>
    public sealed class CameraRig
    {
        private readonly CinemachineOrbitalFollow _follow;
        private readonly CinemachineRotationComposer _lookAt;

        internal CameraRig(GameObject root, CameraSettings settings, Camera outputCamera)
        {
            VirtualCamera = root.AddComponent<CinemachineCamera>();
            VirtualCamera.Lens = LensSettings.FromCamera(outputCamera);
            VirtualCamera.StandbyUpdate = CinemachineVirtualCameraBase.StandbyUpdateMode.Never;
            _follow = root.AddComponent<CinemachineOrbitalFollow>();
            _lookAt = root.AddComponent<CinemachineRotationComposer>();
            ApplySettings(settings);
        }

        /// <summary>供特殊玩法添加 Cinemachine 扩展；镜头创建、激活和销毁仍由 CameraSystem 管理。</summary>
        public CinemachineCamera VirtualCamera { get; }
        public CameraSettings Settings { get; private set; }
        public Transform FollowTarget => VirtualCamera != null ? VirtualCamera.Follow : null;
        public Transform LookAtTarget => VirtualCamera != null ? VirtualCamera.LookAt : null;

        public void ApplySettings(CameraSettings settings)
        {
            EnsureAlive();
            settings.Validate();
            settings.Yaw = Mathf.Repeat(settings.Yaw, 360);
            settings.Pitch = Mathf.Clamp(settings.Pitch, settings.MinPitch, settings.MaxPitch);
            settings.Distance = Mathf.Clamp(settings.Distance, settings.MinDistance, settings.MaxDistance);
            Settings = settings;
            _follow.TrackerSettings.BindingMode = BindingMode.WorldSpace;
            _follow.TrackerSettings.PositionDamping = settings.PositionDamping;
            // 轨道轴由业务显式驱动，原生轨道组件为主动绕转提供观察阻尼补偿。
            _follow.OrbitStyle = CinemachineOrbitalFollow.OrbitStyles.Sphere;
            _follow.TargetOffset = settings.TargetOffset;
            _follow.Radius = settings.Distance;
            _follow.HorizontalAxis.Range = new Vector2(0, 360);
            _follow.HorizontalAxis.Wrap = true;
            _follow.HorizontalAxis.Value = settings.Yaw;
            _follow.HorizontalAxis.Recentering.Enabled = false;
            _follow.VerticalAxis.Range = new Vector2(settings.MinPitch, settings.MaxPitch);
            _follow.VerticalAxis.Wrap = false;
            _follow.VerticalAxis.Value = settings.Pitch;
            _follow.VerticalAxis.Recentering.Enabled = false;
            _follow.RadialAxis.Range = Vector2.one;
            _follow.RadialAxis.Value = 1;
            _follow.RadialAxis.Recentering.Enabled = false;
            _lookAt.TargetOffset = settings.TargetOffset;
            _lookAt.Damping = settings.RotationDamping;
            VirtualCamera.Lens.FieldOfView = settings.FieldOfView;
        }

        /// <summary>省略观察目标时看向跟随目标；两个目标都为空时保留当前固定机位。</summary>
        public void SetTargets(Transform follow, Transform lookAt = null)
        {
            EnsureAlive();
            VirtualCamera.Follow = follow;
            VirtualCamera.LookAt = lookAt != null ? lookAt : follow;
            VirtualCamera.PreviousStateIsValid = false;
        }

        /// <summary>清理跟随和观察引用；退出时允许 Unity 已先销毁底层组件。</summary>
        public void ClearTargets()
        {
            if (VirtualCamera != null)
            {
                SetTargets(null);
            }
        }

        /// <summary>由上层传入角度增量；本模块不直接读取设备输入。</summary>
        public void Rotate(float yawDelta, float pitchDelta)
        {
            var settings = Settings;
            settings.Yaw += yawDelta;
            settings.Pitch += pitchDelta;
            ApplySettings(settings);
        }

        /// <summary>正数拉远、负数拉近，距离限制由镜头参数决定。</summary>
        public void Zoom(float distanceDelta)
        {
            var settings = Settings;
            settings.Distance += distanceDelta;
            ApplySettings(settings);
        }

        public void SetFieldOfView(float fieldOfView)
        {
            var settings = Settings;
            settings.FieldOfView = fieldOfView;
            ApplySettings(settings);
        }

        public void SetPose(Vector3 position, Quaternion rotation)
        {
            SetTargets(null);
            VirtualCamera.ForceCameraPosition(position, rotation);
        }

        /// <summary>同空间瞬移时保留镜头相对位置；跨空间重置通过 CameraSystem.SnapToTarget。</summary>
        public void NotifyTargetWarped(Transform target, Vector3 positionDelta)
        {
            EnsureAlive();
            VirtualCamera.OnTargetObjectWarped(target, positionDelta);
        }

        private void EnsureAlive()
        {
            if (VirtualCamera == null)
            {
                throw new ObjectDisposedException(nameof(CameraRig));
            }
        }
    }
}
