using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Assets.Scripts.DE.Client.UI
{
    /// <summary>UGUI 和 TMP 输入框通过 BaseInput 查询触屏与输入法，设备状态由 Input System 提供。</summary>
    public sealed class PlayerTextInput : BaseInput
    {
        private Keyboard _keyboard;
        private string _composition = string.Empty;
        private Vector2 _cursor;

        public override bool touchSupported => Touchscreen.current != null;
        public override string compositionString => _composition;

        public override IMECompositionMode imeCompositionMode
        {
            get => _keyboard == null ? IMECompositionMode.Auto : IMECompositionMode.On;
            set
            {
                StopComposition();
                if (value == IMECompositionMode.On && Keyboard.current != null)
                {
                    _keyboard = Keyboard.current;
                    _keyboard.onIMECompositionChange += OnComposition;
                    _keyboard.SetIMEEnabled(true);
                }
            }
        }

        public override Vector2 compositionCursorPos
        {
            get => _cursor;
            set
            {
                _cursor = value;
                _keyboard?.SetIMECursorPosition(value);
            }
        }

        private void OnComposition(IMECompositionString text) => _composition = text.ToString();

        private void StopComposition()
        {
            if (_keyboard == null)
            {
                return;
            }
            _keyboard.onIMECompositionChange -= OnComposition;
            _keyboard.SetIMEEnabled(false);
            _keyboard = null;
            _composition = string.Empty;
        }

        protected override void OnDisable()
        {
            StopComposition();
            base.OnDisable();
        }
    }
}
