using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Assets.Scripts.DE.Client.Framework
{
    /// <summary>Application 级摄像机模块；拥有 Brain、镜头集合及输出调度，不依赖实体、空间或玩法。</summary>
    public sealed class CameraSystem
    {
        private readonly List<CameraRig> _cameras = new List<CameraRig>();
        private GameObject _root;
        private bool _snapPending;

        public static CameraSystem Instance { get; internal set; }
        public Camera OutputCamera { get; private set; }
        public CinemachineBrain Brain { get; private set; }
        public CameraRig ActiveCamera { get; private set; }
        public IReadOnlyList<CameraRig> Cameras => _cameras.AsReadOnly();

        /// <summary>为应用输出相机创建并配置唯一的 Brain；GameInstance 创建前由 ApplicationRoot 调用。</summary>
        public void Init(Camera outputCamera)
        {
            if (_root != null)
            {
                throw new InvalidOperationException("CameraSystem is already initialized.");
            }
            if (outputCamera == null)
            {
                throw new ArgumentNullException(nameof(outputCamera), "CameraSystem requires a valid output Camera.");
            }
            if (outputCamera.GetComponent<CinemachineBrain>() != null)
            {
                throw new InvalidOperationException("Output Camera must not have a preconfigured CinemachineBrain; CameraSystem owns its lifecycle.");
            }
            OutputCamera = outputCamera;
            Brain = outputCamera.gameObject.AddComponent<CinemachineBrain>();
            Brain.enabled = false;
            Brain.UpdateMethod = CinemachineBrain.UpdateMethods.ManualUpdate;
            Brain.BlendUpdateMethod = CinemachineBrain.BrainUpdateMethods.LateUpdate;
            Brain.ChannelMask = OutputChannels.Default;
            _root = new GameObject("CameraSystem");
            Object.DontDestroyOnLoad(_root);
        }

        public CameraRig CreateCamera(string name, CameraSettings settings)
        {
            if (_root == null)
            {
                throw new InvalidOperationException("CameraSystem must be initialized before creating cameras.");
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

        /// <summary>切换镜头并设置过渡时长；零时长在 LateUpdate 直接切换，其他时长由 Cinemachine 混合。</summary>
        public void ActivateCamera(CameraRig camera, float blendDuration = 0.3f)
        {
            RequireLiveCamera(camera);
            if (!CameraSettings.IsFinite(blendDuration) || blendDuration < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(blendDuration));
            }
            if (ActiveCamera != null)
            {
                ActiveCamera.VirtualCamera.Priority = 0;
            }
            ActiveCamera = camera;
            _snapPending = false;
            Brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, blendDuration);
            camera.VirtualCamera.Priority = 100;
            camera.VirtualCamera.gameObject.SetActive(true);
            Brain.enabled = true;
            if (blendDuration == 0)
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
            RequireOwned(camera);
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
                throw new ArgumentException("CameraRig must be owned by this CameraSystem.", nameof(camera));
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
