using Assets.Scripts.DE.Client.Framework;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>跟随本人最终显示位置，处理本地观察、回跟和缩放。</summary>
    internal sealed class BattlePresentationCamera
    {
        // 单路沿世界 +X 从蓝方通向红方。双方共用左下到右上的视角。
        internal const float CameraYaw = 45f;
        private const float ReturnDuration = 0.15f;
        private const int HalfWidth = 80;
        private const int HalfHeight = 18;
        private static readonly Plane Ground = new Plane(Vector3.up, Vector3.zero);
        private CameraRig _camera;
        private Vector3 _localPosition;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal Vector3 CameraFocus => _focus.position;
#endif
        private Transform _focus, _viewTarget;
        private bool _follow = true;
        private Vector3 _returnFrom;
        private double _returnEnd;
        private bool _dragging;
        private Vector3 _dragStart;

        internal bool CameraReady => CameraModule.Instance.IsReady(_camera);

        internal void Observe(Vector3 point)
        {
            _follow = false;
            _returnEnd = 0;
            _focus.position = new Vector3(Mathf.Clamp(point.x, -HalfWidth, HalfWidth), 0,
                Mathf.Clamp(point.z, -HalfHeight, HalfHeight));
        }

        internal void Follow(bool smooth = false)
        {
            _dragging = false;
            _follow = true;
            _returnFrom = _focus.position;
            _returnEnd = smooth ? Time.unscaledTimeAsDouble + ReturnDuration : 0;
            if (!smooth)
            {
                _focus.position = _localPosition;
            }
        }

        internal void Init(Transform parent, Vector3 localPosition)
        {
            _localPosition = localPosition;
            _focus = new GameObject("Camera focus").transform;
            _focus.SetParent(parent, false);
            _focus.position = _localPosition;
            var settings = CameraSettings.Default;
            settings.Yaw = CameraYaw;
            settings.Pitch = 55;
            settings.Distance = 21;
            settings.MinDistance = 14;
            settings.MaxDistance = 28;
            settings.FieldOfView = 38;
            settings.TargetOffset = Vector3.zero;
            settings.PositionDamping = Vector3.zero;
            settings.RotationDamping = Vector2.zero;
            _camera = CameraModule.Instance.CreateCamera("Battle", settings);
            // 震屏仅偏移镜头目标，拖动和回跟始终使用未偏移的观察点。
            _viewTarget = new GameObject("Cue offset").transform;
            _viewTarget.SetParent(_focus, false);
            _camera.SetTargets(_viewTarget, _viewTarget);
            CameraModule.Instance.ActivateCamera(_camera, BlendParam.Cut);
        }

        /// <summary>每轮跟随最终显示位置。拖动、缩放和回跟由本局输入控制器驱动。</summary>
        internal void Render(Vector3 localPosition, Vector3 cueOffset)
        {
            _viewTarget.localPosition = cueOffset;
            _localPosition = localPosition;
            if (_follow)
            {
                // 回跟目标每帧取校正后的本人位置，结束后直接跟随，不给正常走位叠加阻尼。
                float remaining = (float)(_returnEnd - Time.unscaledTimeAsDouble);
                _focus.position = remaining > 0
                    ? Vector3.Lerp(_returnFrom, _localPosition, Mathf.SmoothStep(0, 1, 1 - remaining / ReturnDuration))
                    : _localPosition;
            }
        }

        internal void StopDrag() => _dragging = false;

        internal static bool TryGroundPoint(Vector2 screen, out Vector3 point)
        {
            var ray = CameraModule.Instance.OutputCamera.ScreenPointToRay(screen);
            bool hit = Ground.Raycast(ray, out float distance);
            point = ray.GetPoint(distance);
            return hit;
        }

        internal void PanAndZoom(Vector2 position, bool startDrag, bool held, float scroll)
        {
            _dragging &= held;
            if (!startDrag && !_dragging && scroll == 0)
            {
                return;
            }
            if (scroll != 0)
            {
                _camera.Zoom(-scroll * 1.5f);
            }
            if (!TryGroundPoint(position, out var point))
            {
                return;
            }
            if (startDrag)
            {
                _dragging = true;
                _dragStart = point;
                _follow = false;
            }
            if (_dragging)
            {
                Observe(_focus.position + _dragStart - point);
            }
        }

        internal void UnInit()
        {
            if (_camera != null)
            {
                CameraModule.Instance.DestroyCamera(_camera);
                _camera = null;
            }
        }
    }
}
