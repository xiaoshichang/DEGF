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
        private bool _refreshed;
        internal BattleAbilityInputController Input { get; set; }

        internal void Init(AbilitySlot slot, RectTransform cancel)
        {
            _slot = slot;
            _body = (RectTransform)transform.parent;
            _cancel = cancel;
            _graphic = GetComponent<BattleControlGraphic>();
        }

        internal void Refresh(TMPro.TMP_Text hint, FixedNumerics.FixedPoint now)
        {
            var spec = Input.Hero.Abilities[_slot];
            if (spec.Ability.Graph == null)
            {
                return;
            }
            var action = Input.Hero.Action.Current;
            _refreshed = action.Slot == _slot && action.Phase == AbilityPhase.Recovery &&
                spec.CooldownEnd == action.PhaseStartTime && spec.Ability.CooldownSeconds > 0;
            float remaining = (spec.CooldownEnd - now).ToFloat();
            _graphic.SetCooldown(remaining > 0 ? remaining / spec.Ability.CooldownSeconds.ToFloat() : 0);
            if (spec.Ability.MaxCharges > 0 && remaining <= 0)
            {
                var count = spec.ChargesAt(now);
                var next = (spec.NextRechargeAt(now) - now).ToFloat();
                _graphic.SetCooldown(Mathf.Max(0, next) / spec.Ability.RechargeSeconds.ToFloat());
                if (next > 0) hint.SetText("{0}   {1:1}s", count, Mathf.Ceil(next * 10) / 10);
                else hint.SetText("{0}/{1}", count, spec.Ability.MaxCharges);
            }
            else if (spec.OverrideBuffInstanceId != 0 && _slot != AbilitySlot.BasicAttack && remaining <= 0 && spec.OverrideEnd > now)
            {
                _refreshed = true;
                hint.SetText(Input.ButtonHint(_slot) + " {0:1}", Mathf.Ceil((spec.OverrideEnd - now).ToFloat() * 10) / 10);
            }
            else if (remaining > 0)
            {
                hint.SetText("{0:1}s", Mathf.Ceil(remaining * 10) / 10);
            }
            else
            {
                hint.text = spec.IsToggleActive ? "ON" : Input.Hero.Resources.CurrentMana < spec.Ability.ManaCost ? "NO MP" : Input.ButtonHint(_slot);
            }
        }

        internal void Highlight(in BattleAbilityInputState state)
        {
            if (Input == null)
            {
                _graphic.SetCooldown(0);
            }
            _graphic.Highlight = state.Phase != BattleAbilityInputPhase.Idle && state.Slot == _slot ||
                Input != null && (Input.Hero.Abilities[_slot].IsToggleActive || _refreshed);
        }

        internal static bool Cancelled(PointerEventData e) =>
            e is ExtendedPointerEventData data && (data.device is { added: false }
                || data.control?.parent is TouchControl touch && touch.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Canceled);

        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || Input == null)
            {
                return;
            }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_body, e.position, null, out var position);
            Input.Press(_slot, e.pointerId, position);
        }

        public void OnDrag(PointerEventData e) => Forward(e, false);
        public void OnPointerUp(PointerEventData e) => Forward(e, true);

        private void Forward(PointerEventData e, bool release)
        {
            if (e.button != PointerEventData.InputButton.Left || Input == null)
            {
                return;
            }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_body, e.position, null, out var position);
            bool cancel = RectTransformUtility.RectangleContainsScreenPoint(_cancel, e.position)
                || !Screen.safeArea.Contains(e.position) || Cancelled(e);
            Input.Drag(_slot, e.pointerId, position, cancel, release);
        }

        private void OnDisable()
        {
            if (Input?.State.Slot == _slot)
            {
                Input.Cancel();
            }
        }
    }
}
