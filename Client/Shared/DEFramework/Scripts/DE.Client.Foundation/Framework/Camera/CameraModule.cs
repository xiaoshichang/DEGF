using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Assets.Scripts.DE.Client.Framework
{
    /// <summary>Application 级摄像机模块；拥有 Brain、镜头集合及输出调度，不依赖实体、空间或玩法。</summary>
    public sealed class CameraModule
    {
        private readonly List<CameraRig> _cameras = new List<CameraRig>();
        private GameObject _root;
        private bool _snapPending;

        public static CameraModule Instance { get; internal set; }
        public Camera OutputCamera { get; private set; }
        public CinemachineBrain Brain { get; private set; }
        public CameraRig ActiveCamera { get; private set; }
        /// <summary>当前输出是否仍在镜头间混合，供上层延迟释放出场镜头资源。</summary>
        public bool IsBlending => Brain != null && Brain.IsBlending;
        public IReadOnlyList<CameraRig> Cameras => _cameras.AsReadOnly();

        /// <summary>为应用输出相机创建并配置唯一的 Brain；GameInstance 创建前由 ApplicationRoot 调用。</summary>
        public void Init(Camera outputCamera)
        {
            if (_root != null)
            {
                throw new InvalidOperationException("CameraModule is already initialized.");
            }
            if (outputCamera == null)
            {
                throw new ArgumentNullException(nameof(outputCamera), "CameraModule requires a valid output Camera.");
            }
            if (outputCamera.GetComponent<CinemachineBrain>() != null)
            {
                throw new InvalidOperationException("Output Camera must not have a preconfigured CinemachineBrain; CameraModule owns its lifecycle.");
            }
            OutputCamera = outputCamera;
            Brain = outputCamera.gameObject.AddComponent<CinemachineBrain>();
            Brain.enabled = false;
            Brain.UpdateMethod = CinemachineBrain.UpdateMethods.ManualUpdate;
            Brain.BlendUpdateMethod = CinemachineBrain.BrainUpdateMethods.LateUpdate;
            Brain.ChannelMask = OutputChannels.Default;
            _root = new GameObject("CameraModule");
            Object.DontDestroyOnLoad(_root);
        }

        public CameraRig CreateCamera(string name, CameraSettings settings)
        {
            if (_root == null)
            {
                throw new InvalidOperationException("CameraModule must be initialized before creating cameras.");
            }
            settings.Validate();
            var root = new GameObject(string.IsNullOrWhiteSpace(name) ? "CameraRig" : name);
            root.SetActive(false);
            root.transform.SetParent(_root.transform, false);
            root.transform.SetPositionAndRotation(OutputCamera.transform.position, OutputCamera.transform.rotation);
            var camera = new CameraRig(root, settings, OutputCamera);
            _cameras.Add(camera);
            return camera;
        }

        /// <summary>按指定方式切换镜头；Cut 在 LateUpdate 直接切换，其他类型按指定时长混合。</summary>
        public void ActivateCamera(CameraRig camera, BlendParam blendParam)
        {
            RequireLiveCamera(camera);
            CinemachineBlendDefinition.Styles style;
            switch (blendParam.BlendType)
            {
                case BlendType.Cut: style = CinemachineBlendDefinition.Styles.Cut; break;
                case BlendType.Linear: style = CinemachineBlendDefinition.Styles.Linear; break;
                case BlendType.EaseInOut: style = CinemachineBlendDefinition.Styles.EaseInOut; break;
                case BlendType.EaseIn: style = CinemachineBlendDefinition.Styles.EaseIn; break;
                case BlendType.EaseOut: style = CinemachineBlendDefinition.Styles.EaseOut; break;
                default: throw new ArgumentOutOfRangeException(nameof(blendParam));
            }
            if (ActiveCamera != null)
            {
                ActiveCamera.VirtualCamera.Priority = 0;
            }
            ActiveCamera = camera;
            _snapPending = false;
            Brain.DefaultBlend = new CinemachineBlendDefinition(style, blendParam.Duration);
            camera.VirtualCamera.Priority = 100;
            camera.VirtualCamera.gameObject.SetActive(true);
            Brain.enabled = true;
            if (blendParam.BlendType == BlendType.Cut)
            {
                SnapToTarget(camera);
            }
        }

        /// <summary>取消历史混合与阻尼，在下一次 LateUpdate 写入输出；IsReady 确认后才交还控制权。</summary>
        public void SnapToTarget(CameraRig camera)
        {
            RequireLiveCamera(camera);
            camera.VirtualCamera.PreviousStateIsValid = false;
            if (!ReferenceEquals(ActiveCamera, camera))
            {
                return;
            }
            Brain.enabled = false;
            Brain.enabled = true;
            _snapPending = true;
        }

        public bool IsReady(CameraRig camera)
        {
            return ReferenceEquals(ActiveCamera, camera) && !_snapPending && Brain != null && Brain.isActiveAndEnabled
                && ReferenceEquals(Brain.ActiveVirtualCamera, camera.VirtualCamera) && camera.VirtualCamera.PreviousStateIsValid;
        }

        /// <summary>停止控制并冻结当前输出；切图、退出玩法时先解除目标，避免继续跟随旧表现。</summary>
        public void DeactivateCamera(CameraRig camera)
        {
            RequireOwned(camera);
            if (!ReferenceEquals(ActiveCamera, camera))
            {
                if (camera.VirtualCamera != null)
                {
                    camera.VirtualCamera.gameObject.SetActive(false);
                }
                return;
            }
            ActiveCamera = null;
            _snapPending = false;
            if (Brain != null)
            {
                Brain.enabled = false;
            }
            foreach (var item in _cameras)
            {
                if (item.VirtualCamera != null)
                {
                    item.VirtualCamera.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>在 ApplicationRoot.LateUpdate 推进一次 Cinemachine，晚于游戏逻辑和模型坐标更新。</summary>
        public void LateUpdate()
        {
            if (ActiveCamera != null && Brain != null && Brain.isActiveAndEnabled)
            {
                _snapPending = false;
                Brain.ManualUpdate();
            }
        }

        public void DestroyCamera(CameraRig camera)
        {
            DeactivateCamera(camera);
            _cameras.Remove(camera);
            if (camera.VirtualCamera != null)
            {
                Object.Destroy(camera.VirtualCamera.gameObject);
            }
        }

        private void RequireOwned(CameraRig camera)
        {
            if (camera == null || !_cameras.Contains(camera))
            {
                throw new ArgumentException("CameraRig must be owned by this CameraModule.", nameof(camera));
            }
        }

        private void RequireLiveCamera(CameraRig camera)
        {
            RequireOwned(camera);
            if (camera.VirtualCamera == null)
            {
                throw new ObjectDisposedException(nameof(CameraRig));
            }
        }

        /// <summary>玩法系统清理后释放全部镜头，并销毁本模块创建和管理的 Brain。</summary>
        public void UnInit()
        {
            ActiveCamera = null;
            _snapPending = false;
            if (_root != null)
            {
                _root.SetActive(false);
                Object.Destroy(_root);
                _root = null;
            }
            _cameras.Clear();
            if (Brain != null)
            {
                Brain.enabled = false;
                Object.Destroy(Brain);
            }
            Brain = null;
            OutputCamera = null;
        }
    }
}
