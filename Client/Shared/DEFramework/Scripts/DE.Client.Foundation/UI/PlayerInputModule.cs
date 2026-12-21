using Assets.Scripts.DE.Client.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace Assets.Scripts.DE.Client.UI
{
    /// <summary>由 Input System 的 UI 动作分发指针和导航事件，暂停期间丢弃输入。</summary>
    public sealed class PlayerInputModule : InputSystemUIInputModule
    {
        private bool _processing;
        private bool _suspendPending;

        public override void UpdateModule()
        {
            // EventSystem 在失焦时也会调用 UpdateModule。
            if (!eventSystem.isFocused)
            {
                SuspendInput();
            }
        }

        public override void Process()
        {
            // EventSystem 在模块禁用后仍可能持有 currentInputModule。
            if (!isActiveAndEnabled)
            {
                return;
            }

            _processing = true;
            try
            {
                base.Process();
                // UGUI 的自动导航可能跨过透明遮罩，不能让焦点留在下层 HUD。
                var screen = InputModule.Instance.TopScreen;
                var selected = eventSystem.currentSelectedGameObject;
                if (screen != null && selected != null && !selected.transform.IsChildOf(screen.transform))
                {
                    eventSystem.SetSelectedGameObject(null);
                }
            }
            finally
            {
                _processing = false;
                if (_suspendPending)
                {
                    _suspendPending = false;
                    SuspendInput();
                }
            }
        }

        internal void SuspendInput()
        {
            if (!enabled)
            {
                return;
            }
            // 在事件回调内禁用时，不能在基类遍历指针的途中清空指针数组。
            if (_processing)
            {
                _suspendPending = true;
                return;
            }

            enabled = false;
            eventSystem.SetSelectedGameObject(null);
            InputSystem.onAfterUpdate += TryResume;
        }

        private void TryResume()
        {
            if (!eventSystem.isFocused || !UIModule.Instance.CanPlayerInput
                || Touchscreen.current?.primaryTouch.press.isPressed == true || Mouse.current?.leftButton.isPressed == true)
            {
                return;
            }

            InputSystem.onAfterUpdate -= TryResume;
            enabled = true;
        }

        internal void Shutdown()
        {
            InputSystem.onAfterUpdate -= TryResume;
            enabled = false;
            UnassignActions();
        }

        protected override void OnDestroy()
        {
            InputSystem.onAfterUpdate -= TryResume;
            base.OnDestroy();
        }
    }
}
