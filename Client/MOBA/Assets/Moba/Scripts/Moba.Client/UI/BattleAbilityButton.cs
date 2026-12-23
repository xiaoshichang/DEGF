using Moba.Battle;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;

namespace Moba.Client
{
    /// <summary>只转发从本键按下的事件。拖出按钮后继续持有原触点，抬手使用最终位置。</summary>
    internal sealed class BattleAbilityButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IDragHandler, IInitializePotentialDragHandler
    {
        private AbilitySlot _slot;
        private RectTransform _body;
        private RectTransform _cancel;
        private BattleControlGraphic _graphic;
        internal BattleAbilityInputController Input { get; set; }

        internal void Init(AbilitySlot slot, RectTransform cancel)
        {
            _slot = slot;
            _body = (RectTransform)transform.parent;
            _cancel = cancel;
            _graphic = GetComponent<BattleControlGraphic>();
        }

        internal void Highlight(in BattleAbilityInputState state)
        {
            _graphic.Highlight = state.Phase != BattleAbilityInputPhase.Idle && state.Slot == _slot;
        }

        internal static bool Cancelled(PointerEventData e) =>
            e is ExtendedPointerEventData data && (data.device is { added: false }
                || data.control?.parent is TouchControl touch && touch.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Canceled);

        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || Input == null) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_body, e.position, null, out var position);
            Input.Press(_slot, e.pointerId, position);
        }

        public void OnDrag(PointerEventData e) => Forward(e, false);
        public void OnPointerUp(PointerEventData e) => Forward(e, true);

        private void Forward(PointerEventData e, bool release)
        {
            if (e.button != PointerEventData.InputButton.Left || Input == null) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_body, e.position, null, out var position);
            bool cancel = RectTransformUtility.RectangleContainsScreenPoint(_cancel, e.position)
                || !Screen.safeArea.Contains(e.position) || Cancelled(e);
            Input.Drag(_slot, e.pointerId, position, cancel, release);
        }

        private void OnDisable()
        {
            if (Input?.State.Slot == _slot) Input.Cancel();
        }
    }
}
