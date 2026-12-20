using Assets.Scripts.DE.Client.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Moba.Client
{
    /// <summary>手势归属只在按下时确定。按钮在本层之上，由 UGUI 独立处理。</summary>
    [DefaultExecutionOrder(-100)]
    internal sealed class BattleGestures : Image, IPointerDownHandler, IPointerUpHandler,
        IInitializePotentialDragHandler, IDragHandler
    {
        internal const float Radius = 88;
        private static readonly Vector2 Rest = new(186, 166);
        private ClientBattle _battle;
        private BattleCamera ViewCamera => _battle.Presentation.Camera;
        private RectTransform _mapRect;
        private BattleMinimap _map;
        private RectTransform _stick;
        private RectTransform _knob;
        private int? _move;
        private Mouse _moveMouse;
        private int? _look;
        private Vector2 _origin;

        internal void Bind(ClientBattle battle, RectTransform mapRect, BattleMinimap map,
            RectTransform stick, RectTransform knob)
        {
            _battle = battle;
            _mapRect = mapRect;
            _map = map;
            _stick = stick;
            _knob = knob;
            ResetStick();
        }

        internal void Unbind()
        {
            Cancel();
            _map = null;
            _battle = null;
        }

        // 仅小地图和摇杆拦截键鼠，左下空白区只接收左键或触摸。
        public override bool Raycast(Vector2 screen, Camera eventCamera)
        {
            if (_battle == null || !base.Raycast(screen, eventCamera))
            {
                return false;
            }
            if (RectTransformUtility.RectangleContainsScreenPoint(_mapRect, screen)
                || RectTransformUtility.RectangleContainsScreenPoint(_stick, screen))
            {
                return true;
            }
            return (Mouse.current?.leftButton.isPressed == true || Touchscreen.current?.primaryTouch.press.isPressed == true)
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screen, eventCamera, out var local)
                && local.x < 0 && local.y < 0;
        }

        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || !InputModule.Instance.CanReadInput || !ViewCamera.CameraReady)
            {
                return;
            }
            if (RectTransformUtility.RectangleContainsScreenPoint(_mapRect, e.position))
            {
                if (_look.HasValue)
                {
                    return;
                }
                _look = e.pointerId;
                ObserveMap(e.position);
            }
            else
            {
                if (_move.HasValue || _battle.FrameStateSync.IsStopped)
                {
                    return;
                }
                _move = e.pointerId;
                _moveMouse = ((ExtendedPointerEventData)e).device as Mouse;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, e.position, null, out _origin);
                _stick.anchoredPosition = _origin - rectTransform.rect.min;
            }
            ViewCamera.TouchActive = true;
        }

        public void OnDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left)
            {
                return;
            }
            if (e.pointerId == _move && _moveMouse == null)
            {
                MoveStick(e.position);
            }
            else if (e.pointerId == _look)
            {
                ObserveMap(e.position);
            }
        }

        private void MoveStick(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screen, null, out var local);
            var delta = local - _origin;
            _knob.anchoredPosition = Vector2.ClampMagnitude(delta, Radius);
            var previous = _battle.Input.StickDirection;
            var thresholds = _battle.Input.StickThresholds;
            float threshold = previous == Vector2.zero ? thresholds.StartRadius : thresholds.ReleaseRadius;
            if (delta.sqrMagnitude < threshold * threshold)
            {
                _battle.Input.ReleaseStick();
                return;
            }
            var camera = CameraModule.Instance.OutputCamera.transform;
            var right = new Vector2(camera.right.x, camera.right.z).normalized;
            var forward = new Vector2(camera.forward.x, camera.forward.z).normalized;
            var direction = (right * delta.x + forward * delta.y).normalized;
            // 和上次接受的方向比较，缓慢连续画圈也能累积到转向阈值。
            if (previous == Vector2.zero || Vector2.Angle(previous, direction) >= thresholds.TurnDegrees)
            {
                _battle.Input.StickDirection = direction;
            }
        }

        private void ObserveMap(Vector2 screen) => ViewCamera.Observe(_map.WorldPoint(screen));

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left)
            {
                return;
            }
            if (_move == e.pointerId)
            {
                ReleaseMove();
                return;
            }
            else if (_look == e.pointerId)
            {
                _look = null;
                ViewCamera.Follow(smooth: true);
            }
            else
            {
                return;
            }
            ViewCamera.TouchActive = _move.HasValue || _look.HasValue;
        }

        private void ReleaseMove()
        {
            _move = null;
            _moveMouse = null;
            ResetStick();
            ViewCamera.TouchActive = _look.HasValue;
        }

        private void ResetStick()
        {
            _stick.anchoredPosition = Rest;
            _knob.anchoredPosition = Vector2.zero;
            _battle.Input.ReleaseStick();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && (_move.HasValue || _look.HasValue))
            {
                Cancel();
            }
        }

        private void Update()
        {
            if (!_move.HasValue && !_look.HasValue)
            {
                return;
            }
            if (!InputModule.Instance.CanReadInput || !EventSystem.current.isFocused)
            {
                Cancel();
            }
            else if (_move.HasValue && _battle.FrameStateSync.IsStopped)
            {
                ReleaseMove();
            }
            // 由 UGUI 决定归属。左键被摇杆捕获后在战斗更新前采样，不依赖 EventSystem 和游戏 Update 的先后顺序。
            else if (_moveMouse != null)
            {
                if (_moveMouse.added && _moveMouse.leftButton.isPressed)
                {
                    MoveStick(_moveMouse.position.ReadValue());
                }
                else
                {
                    ReleaseMove();
                }
            }
        }

        private void Cancel()
        {
            // 离房时对局可能先于面板清理，不能再访问已经销毁的镜头。
            if (_battle?.Presentation.Camera != null)
            {
                ResetStick();
                if (_look.HasValue)
                {
                    ViewCamera.Follow();
                }
                ViewCamera.TouchActive = false;
            }
            _move = _look = null;
            _moveMouse = null;
        }

        protected override void OnDisable()
        {
            Cancel();
            base.OnDisable();
        }
    }
}
