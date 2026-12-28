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
        private BattleInputController _controller;
        private RectTransform _mapRect;
        private BattleMinimap _map;
        private RectTransform _stick;
        private RectTransform _knob;
        private int? _move;
        private Mouse _moveMouse;
        private int? _look;
        private Vector2 _origin;

        internal void Bind(BattleInputController controller, RectTransform mapRect, BattleMinimap map,
            RectTransform stick, RectTransform knob)
        {
            _controller = controller;
            _controller.Cancelled += Cancel;
            _mapRect = mapRect;
            _map = map;
            _stick = stick;
            _knob = knob;
            ResetStick();
        }

        internal void Unbind()
        {
            if (_controller == null)
            {
                return;
            }
            _controller.Cancelled -= Cancel;
            Cancel();
            _map = null;
            _controller = null;
        }

        // 等待点选时才向整个战场扩展。上层按钮、头像和菜单仍由 UGUI 优先处理。
        public override bool Raycast(Vector2 screen, Camera eventCamera)
        {
            if (_controller == null || !base.Raycast(screen, eventCamera))
            {
                return false;
            }
            if (_controller.Abilities?.State.Selecting == true || RectTransformUtility.RectangleContainsScreenPoint(_mapRect, screen)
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
            if (e.button != PointerEventData.InputButton.Left || _controller?.Abilities == null || !_controller.CanControl)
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
                if (_controller.Abilities.BeginPick(e.pointerId, e.position))
                {
                    return;
                }
                if (!TryStartMove(e))
                {
                    return;
                }
            }
            _controller.BeginGesture();
        }

        private bool TryStartMove(PointerEventData e)
        {
            if (_move.HasValue || _controller.MovementStopped)
            {
                return false;
            }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, e.pressPosition, null, out var origin);
            if ((origin.x >= 0 || origin.y >= 0) && !RectTransformUtility.RectangleContainsScreenPoint(_stick, e.pressPosition))
            {
                return false;
            }
            _move = e.pointerId;
            _moveMouse = (e as ExtendedPointerEventData)?.device as Mouse;
            _origin = origin;
            _stick.anchoredPosition = _origin - rectTransform.rect.min;
            return true;
        }

        private bool Moved(PointerEventData e) =>
            (e.position - e.pressPosition).magnitude >= BattleInputController.StickStartRadius * rectTransform.lossyScale.x;

        public void OnDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || _controller == null)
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
            else if (_controller.Abilities?.State is { Selecting: true } state && state.PointerId == e.pointerId)
            {
                // 只有从摇杆区起步的拖动才转交摇杆。其他区域可以按住调整落点或候选单位。
                if (Moved(e) && TryStartMove(e))
                {
                    _controller.Abilities.EndPick(e.pointerId, e.position, true);
                    MoveStick(e.position);
                }
                else
                {
                    _controller.Abilities.DragPick(e.position, CancelPick(e));
                }
            }
        }

        private bool CancelPick(PointerEventData e) => !Screen.safeArea.Contains(e.position)
            || RectTransformUtility.RectangleContainsScreenPoint(_mapRect, e.position)
            || (e.pointerCurrentRaycast.gameObject != null && e.pointerCurrentRaycast.gameObject != gameObject);

        private void MoveStick(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screen, null, out var local);
            var delta = local - _origin;
            _knob.anchoredPosition = Vector2.ClampMagnitude(delta, Radius);
            _controller.MoveStick(delta);
        }

        private void ObserveMap(Vector2 screen) => _controller.ObserveMap(_map.WorldPoint(screen));

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left)
            {
                return;
            }
            if (_move == e.pointerId)
            {
                ReleaseMove();
            }
            else if (_look == e.pointerId)
            {
                _look = null;
                _controller.EndObserve(smooth: true);
            }
            else if (_controller?.Abilities?.State.Selecting == true)
            {
                var abilities = _controller.Abilities;
                if (abilities.State.PointerId == e.pointerId && (BattleAbilityButton.Cancelled(e) || CancelPick(e)))
                {
                    abilities.Cancel();
                }
                else
                {
                    abilities.EndPick(e.pointerId, e.position, false);
                }
            }
        }

        private void ReleaseMove()
        {
            _move = null;
            _moveMouse = null;
            ResetStick();
            _controller.ReleaseStick();
        }

        private void ResetStick()
        {
            _stick.anchoredPosition = Rest;
            _knob.anchoredPosition = Vector2.zero;
        }

        private void Update()
        {
            if (!_move.HasValue)
            {
                return;
            }
            if (_controller.MovementStopped)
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
            _controller?.Abilities?.Cancel();
            if (_move.HasValue)
            {
                ReleaseMove();
            }
            if (_look.HasValue)
            {
                _look = null;
                _controller.EndObserve(smooth: false);
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                Cancel();
            }
        }

        protected override void OnDisable()
        {
            Cancel();
            base.OnDisable();
        }
    }
}
