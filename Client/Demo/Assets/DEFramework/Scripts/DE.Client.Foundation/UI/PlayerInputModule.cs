using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Assets.Scripts.DE.Client.UI
{
    /// <summary>由 UIManager 安装的设备输入入口，统一约束鼠标、触屏和键盘／手柄导航。</summary>
    public sealed class PlayerInputModule : StandaloneInputModule
    {
        private UIManager _UIManager;
        private bool _IsProcessing;
        private bool _ResetPending;
        private bool _IsResetting;
        private bool _WaitForTouchRelease;

        private bool CanProcessInput => _UIManager != null && eventSystem != null && _UIManager.CanPlayerInput && !_ResetPending;

        private bool HasInputFocus
        {
            get
            {
#if UNITY_EDITOR
                return eventSystem.isFocused || UnityEditor.EditorApplication.isRemoteConnected;
#else
                return eventSystem.isFocused;
#endif
            }
        }

        internal void Bind(UIManager manager)
        {
            _UIManager = manager;
        }

        protected override void Start()
        {
            base.Start();
            // 场景内模块已完成 OnEnable，此时再停用旧模块，避免访问尚未初始化的 EventSystem 缓存。
            _UIManager?.TakeOverPlayerInput(this, eventSystem);
        }

        public override bool ShouldActivateModule()
        {
            return CanProcessInput && base.ShouldActivateModule();
        }

        public override void UpdateModule()
        {
            if (!CanProcessInput || !HasInputFocus)
            {
                _WaitForTouchRelease = input.touchCount > 0;
                SuspendInput();
                return;
            }
            if (input.touchCount == 0)
            {
                _WaitForTouchRelease = false;
            }
            base.UpdateModule();
        }

        public override void ActivateModule()
        {
            if (CanProcessInput)
            {
                base.ActivateModule();
            }
        }

        public override void Process()
        {
            if (!CanProcessInput || !HasInputFocus)
            {
                return;
            }
            _IsProcessing = true;
            try
            {
                // 每次外部分发后重新检查许可；不能让原模块继续分发本帧缓存的其他输入。
                bool used = SendUpdateEventToSelectedObject();
                if (CanProcessInput && !_ProcessTouches() && input.mousePresent)
                {
                    _ProcessMouse();
                }
                if (CanProcessInput && eventSystem.sendNavigationEvents)
                {
                    if (!used)
                    {
                        used = SendMoveEventToSelectedObject();
                    }
                    if (CanProcessInput && !used)
                    {
                        _ProcessSubmit();
                    }
                }
            }
            finally
            {
                _IsProcessing = false;
                if (_ResetPending)
                {
                    _ResetPending = false;
                    _ResetInput();
                }
            }
        }

        protected override void ProcessMove(PointerEventData pointerEvent)
        {
            if (CanProcessInput)
            {
                _ProcessHover(pointerEvent, Cursor.lockState == CursorLockMode.Locked ? null : pointerEvent.pointerCurrentRaycast.gameObject);
            }
        }

        private void _ProcessHover(PointerEventData pointer, GameObject target)
        {
            if (target == null || pointer.pointerEnter == null)
            {
                _ClearHover(pointer);
                if (target == null || !CanProcessInput)
                {
                    return;
                }
            }
            if (pointer.pointerEnter == target)
            {
                if (pointer.IsPointerMoving())
                {
                    for (int index = 0; index < pointer.hovered.Count && CanProcessInput; index++)
                    {
                        ExecuteEvents.Execute(pointer.hovered[index], pointer, ExecuteEvents.pointerMoveHandler);
                    }
                }
                return;
            }

            var commonRoot = FindCommonRoot(pointer.pointerEnter, target);
            var previous = pointer.pointerEnter != null ? pointer.pointerEnter.transform : null;
            while (previous != null && previous.gameObject != commonRoot)
            {
                var exited = previous.gameObject;
                previous = previous.parent;
                pointer.hovered.Remove(exited);
                pointer.fullyExited = true;
                if (CanProcessInput)
                {
                    ExecuteEvents.Execute(exited, pointer, ExecuteEvents.pointerMoveHandler);
                }
                ExecuteEvents.Execute(exited, pointer, ExecuteEvents.pointerExitHandler);
            }
            pointer.pointerEnter = target;
            if (target == null || !CanProcessInput)
            {
                return;
            }
            var current = target.transform;
            while (current != null && current.gameObject != commonRoot && CanProcessInput)
            {
                var entered = current.gameObject;
                pointer.reentered = false;
                pointer.hovered.Add(entered);
                ExecuteEvents.Execute(entered, pointer, ExecuteEvents.pointerEnterHandler);
                if (CanProcessInput)
                {
                    ExecuteEvents.Execute(entered, pointer, ExecuteEvents.pointerMoveHandler);
                }
                current = current != null ? current.parent : null;
            }
        }

        protected override void ProcessDrag(PointerEventData pointerEvent)
        {
            if (!CanProcessInput || !pointerEvent.IsPointerMoving() || Cursor.lockState == CursorLockMode.Locked
                || pointerEvent.pointerDrag == null)
            {
                return;
            }
            float threshold = eventSystem.pixelDragThreshold;
            if (!pointerEvent.dragging && (!pointerEvent.useDragThreshold
                || (pointerEvent.pressPosition - pointerEvent.position).sqrMagnitude >= threshold * threshold))
            {
                ExecuteEvents.Execute(pointerEvent.pointerDrag, pointerEvent, ExecuteEvents.beginDragHandler);
                pointerEvent.dragging = true;
            }
            if (!CanProcessInput || !pointerEvent.dragging)
            {
                return;
            }
            if (pointerEvent.pointerPress != pointerEvent.pointerDrag)
            {
                ExecuteEvents.Execute(pointerEvent.pointerPress, pointerEvent, ExecuteEvents.pointerUpHandler);
                pointerEvent.eligibleForClick = false;
                pointerEvent.pointerPress = null;
                pointerEvent.rawPointerPress = null;
            }
            if (CanProcessInput)
            {
                ExecuteEvents.Execute(pointerEvent.pointerDrag, pointerEvent, ExecuteEvents.dragHandler);
            }
        }

        private bool _ProcessTouches()
        {
            int count = input.touchCount;
            if (_WaitForTouchRelease)
            {
                return count > 0;
            }
            for (int index = 0; index < count && CanProcessInput; index++)
            {
                var touch = input.GetTouch(index);
                if (touch.type == TouchType.Indirect)
                {
                    continue;
                }
                var pointer = GetTouchPointerEventData(touch, out bool pressed, out bool released);
                _ProcessPointerPress(pointer, pressed, released, true);
                if (!CanProcessInput)
                {
                    break;
                }
                if (released)
                {
                    _ClearHover(pointer);
                    RemovePointerData(pointer);
                }
                else
                {
                    ProcessMove(pointer);
                    ProcessDrag(pointer);
                }
            }
            return count > 0;
        }

        private void _ProcessMouse()
        {
            var mouse = GetMousePointerEventData();
            var left = mouse.GetButtonState(PointerEventData.InputButton.Left).eventData;
            _ProcessMouseButton(left, true);
            _ProcessMouseButton(mouse.GetButtonState(PointerEventData.InputButton.Right).eventData, false);
            _ProcessMouseButton(mouse.GetButtonState(PointerEventData.InputButton.Middle).eventData, false);
            if (CanProcessInput && left.buttonData.scrollDelta.sqrMagnitude > 0.0f)
            {
                var target = ExecuteEvents.GetEventHandler<IScrollHandler>(left.buttonData.pointerCurrentRaycast.gameObject);
                ExecuteEvents.ExecuteHierarchy(target, left.buttonData, ExecuteEvents.scrollHandler);
            }
        }

        private void _ProcessMouseButton(MouseButtonEventData data, bool processMove)
        {
            if (!CanProcessInput)
            {
                return;
            }
            _ProcessPointerPress(data.buttonData, data.PressedThisFrame(), data.ReleasedThisFrame(), false);
            if (processMove)
            {
                ProcessMove(data.buttonData);
            }
            ProcessDrag(data.buttonData);
        }

        private void _ProcessSubmit()
        {
            var data = GetBaseEventData();
            if (input.GetButtonDown(submitButton))
            {
                ExecuteEvents.Execute(eventSystem.currentSelectedGameObject, data, ExecuteEvents.submitHandler);
            }
            if (CanProcessInput && input.GetButtonDown(cancelButton))
            {
                ExecuteEvents.Execute(eventSystem.currentSelectedGameObject, data, ExecuteEvents.cancelHandler);
            }
        }

        private void _ProcessPointerPress(PointerEventData pointer, bool pressed, bool released, bool isTouch)
        {
            var target = pointer.pointerCurrentRaycast.gameObject;
            if (pressed)
            {
                pointer.eligibleForClick = true;
                pointer.delta = Vector2.zero;
                pointer.dragging = false;
                pointer.useDragThreshold = true;
                pointer.pressPosition = pointer.position;
                pointer.pointerPressRaycast = pointer.pointerCurrentRaycast;
                DeselectIfSelectionChanged(target, pointer);
                if (!CanProcessInput)
                {
                    return;
                }
                if (isTouch)
                {
                    _ProcessHover(pointer, target);
                }
                if (!CanProcessInput)
                {
                    return;
                }

                var pressedTarget = ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.pointerDownHandler);
                var clickTarget = ExecuteEvents.GetEventHandler<IPointerClickHandler>(target);
                pressedTarget = pressedTarget != null ? pressedTarget : clickTarget;
                pointer.clickCount = pressedTarget == pointer.lastPress && Time.unscaledTime - pointer.clickTime < 0.3f
                    ? pointer.clickCount + 1 : 1;
                pointer.clickTime = Time.unscaledTime;
                pointer.pointerPress = pressedTarget;
                pointer.rawPointerPress = target;
                pointer.pointerClick = clickTarget;
                if (!CanProcessInput)
                {
                    return;
                }
                pointer.pointerDrag = ExecuteEvents.GetEventHandler<IDragHandler>(target);
                ExecuteEvents.Execute(pointer.pointerDrag, pointer, ExecuteEvents.initializePotentialDrag);
            }
            if (!released || !CanProcessInput)
            {
                return;
            }

            var pressedObject = pointer.pointerPress;
            pointer.pointerPress = null;
            ExecuteEvents.Execute(pressedObject, pointer, ExecuteEvents.pointerUpHandler);
            if (!CanProcessInput)
            {
                return;
            }
            var releasedClickTarget = ExecuteEvents.GetEventHandler<IPointerClickHandler>(target);
            if (pointer.pointerClick == releasedClickTarget && pointer.eligibleForClick)
            {
                pointer.eligibleForClick = false;
                ExecuteEvents.Execute(pointer.pointerClick, pointer, ExecuteEvents.pointerClickHandler);
            }
            if (CanProcessInput && pointer.pointerDrag != null && pointer.dragging)
            {
                ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.dropHandler);
            }
            var draggedObject = pointer.dragging ? pointer.pointerDrag : null;
            pointer.eligibleForClick = false;
            pointer.rawPointerPress = null;
            pointer.pointerClick = null;
            pointer.pointerDrag = null;
            pointer.dragging = false;
            ExecuteEvents.Execute(draggedObject, pointer, ExecuteEvents.endDragHandler);
        }

        internal void SuspendInput()
        {
            if (eventSystem == null)
            {
                _ResetPending = false;
                m_PointerData.Clear();
                return;
            }
            _WaitForTouchRelease = input.touchCount > 0;
            // 输入回调可同步关闭输入；等当前分发返回再清理，避免改动正在枚举的触点集合。
            if (_IsProcessing)
            {
                _ResetPending = true;
                return;
            }
            _ResetInput();
        }

        public override void DeactivateModule()
        {
            SuspendInput();
        }

        private void _ResetInput()
        {
            if (eventSystem == null)
            {
                m_PointerData.Clear();
                return;
            }
            if (_IsResetting || (m_PointerData.Count == 0 && eventSystem.currentSelectedGameObject == null))
            {
                return;
            }
            _IsResetting = true;
            try
            {
                foreach (var pointer in new List<PointerEventData>(m_PointerData.Values))
                {
                    var pressed = pointer.pointerPress;
                    var dragged = pointer.dragging ? pointer.pointerDrag : null;
                    pointer.eligibleForClick = false;
                    pointer.pointerPress = null;
                    pointer.rawPointerPress = null;
                    pointer.pointerClick = null;
                    pointer.pointerDrag = null;
                    pointer.dragging = false;
                    ExecuteEvents.Execute(pressed, pointer, ExecuteEvents.pointerUpHandler);
                    ExecuteEvents.Execute(dragged, pointer, ExecuteEvents.endDragHandler);
                }
                // 原模块的 ClearSelection 会额外发 pointerMove；清理仅发退出，不重放输入。
                foreach (var pointer in new List<PointerEventData>(m_PointerData.Values))
                {
                    _ClearHover(pointer);
                }
                m_PointerData.Clear();
                if (eventSystem != null)
                {
                    eventSystem.SetSelectedGameObject(null, GetBaseEventData());
                }
            }
            finally
            {
                _IsResetting = false;
            }
        }

        private static void _ClearHover(PointerEventData pointer)
        {
            var hovered = new List<GameObject>(pointer.hovered);
            pointer.hovered.Clear();
            pointer.pointerEnter = null;
            pointer.fullyExited = true;
            foreach (var target in hovered)
            {
                ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerExitHandler);
            }
        }
    }
}
