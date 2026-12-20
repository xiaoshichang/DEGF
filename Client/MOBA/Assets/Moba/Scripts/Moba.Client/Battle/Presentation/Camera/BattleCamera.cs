using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Moba.Client
{
    /// <summary>跟随本人最终显示位置，处理本地观察、回跟和缩放。</summary>
    internal sealed class BattleCamera
    {
        // 单路沿世界 +X 从蓝方通向红方。双方共用左下到右上的视角。
        internal const float CameraYaw = 45f;
        private const float ReturnDuration = 0.15f;
        private const int HalfWidth = 80;
        private const int HalfHeight = 18;
        private static readonly Plane Ground = new Plane(Vector3.up, Vector3.zero);
        private readonly List<RaycastResult> _hits = new();
        private PointerEventData _mouse;
        private CameraRig _camera;
        private Vector3 _localPosition;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal Vector3 CameraFocus => _focus.position;
#endif
        private Transform _focus;
        private bool _follow = true;
        private Vector3 _returnFrom;
        private double _returnEnd;
        private bool _dragging;
        private Vector3 _dragStart;

        internal bool CameraReady => CameraModule.Instance.IsReady(_camera);
        internal bool TouchActive { get; set; }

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
            _camera.SetTargets(_focus, _focus);
            CameraModule.Instance.ActivateCamera(_camera, BlendParam.Cut);
        }

        /// <summary>更新跟随镜头，保留中键拖动、滚轮缩放和空格回跟。</summary>
        internal void Render(Vector3 localPosition)
        {
            _localPosition = localPosition;
            if (_follow)
            {
                // 回跟目标每帧取校正后的本人位置，结束后直接跟随，不给正常走位叠加阻尼。
                float remaining = (float)(_returnEnd - Time.unscaledTimeAsDouble);
                _focus.position = remaining > 0
                    ? Vector3.Lerp(_returnFrom, _localPosition, Mathf.SmoothStep(0, 1, 1 - remaining / ReturnDuration))
                    : _localPosition;
            }
            var selected = EventSystem.current?.currentSelectedGameObject;
            var mouse = Mouse.current;
            if (!InputModule.Instance.CanReadInput || !CameraReady || TouchActive || mouse?.leftButton.isPressed == true
                || Touchscreen.current?.primaryTouch.press.isPressed == true
                || selected != null && selected.activeInHierarchy &&
                    (selected.TryGetComponent<UnityEngine.UI.InputField>(out var field) && field.isFocused
                    || selected.TryGetComponent<TMPro.TMP_InputField>(out var tmp) && tmp.isFocused))
            {
                _dragging = false;
                return;
            }
            if (Keyboard.current?.spaceKey.wasPressedThisFrame == true)
            {
                Follow();
            }
            if (mouse == null)
            {
                _dragging = false;
                return;
            }
            bool startDrag = mouse.middleButton.wasPressedThisFrame;
            _dragging &= mouse.middleButton.isPressed;
            float scroll = mouse.scroll.y.ReadValue();
            if (!startDrag && !_dragging && scroll == 0)
            {
                return;
            }
            var position = mouse.position.ReadValue();
            if ((startDrag || scroll != 0) && OverUI(position))
            {
                return;
            }
            if (scroll != 0)
            {
                _camera.Zoom(-scroll * 1.5f);
            }
            var ray = CameraModule.Instance.OutputCamera.ScreenPointToRay(position);
            if (!Ground.Raycast(ray, out float distance))
            {
                return;
            }
            var point = ray.GetPoint(distance);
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

        private bool OverUI(Vector2 position)
        {
            var events = EventSystem.current;
            _mouse ??= new PointerEventData(events);
            _mouse.position = position;
            events.RaycastAll(_mouse, _hits);
            bool blocked = _hits.Count > 0;
            _hits.Clear();
            return blocked;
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
