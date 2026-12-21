using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

namespace Assets.Scripts.DE.Client.UI
{
    public partial class UIModule
    {
        private ulong _DisabledPlayerInputSources;
        private PlayerInputModule _PlayerInputModule;
        private CanvasGroup _PlayerInputCanvasGroup;

        /// <summary>所有 source 均允许时才允许输入；由底层输入模块统一检查，业务消费经过筛选的输入。</summary>
        public bool CanPlayerInput => _DisabledPlayerInputSources == 0;

        /// <summary>聚合输入许可改变时通知其他底层输入模块清理持续输入状态；与 Loading、转场生命周期无绑定。</summary>
        public event Action<bool> PlayerInputEnabledChanged;

        /// <summary>source 为业务枚举转换得到的 0～63 位索引；未设置的 source 默认允许输入。</summary>
        public void SetPlayerInputEnabled(uint source, bool enabled)
        {
            if (source >= 64)
            {
                throw new ArgumentOutOfRangeException(nameof(source), source, "Player input source must be between 0 and 63.");
            }

            bool wasEnabled = CanPlayerInput;
            ulong sourceMask = 1UL << (int)source;
            if (enabled)
            {
                _DisabledPlayerInputSources &= ~sourceMask;
            }
            else
            {
                _DisabledPlayerInputSources |= sourceMask;
            }

            if (wasEnabled == CanPlayerInput)
            {
                return;
            }
            if (_PlayerInputCanvasGroup != null)
            {
                _PlayerInputCanvasGroup.interactable = CanPlayerInput;
            }
            if (!CanPlayerInput)
            {
                _PlayerInputModule?.SuspendInput();
            }
            PlayerInputEnabledChanged?.Invoke(CanPlayerInput);
        }

        // 选中输入框并不一定在编辑，例如按 Esc 结束编辑后仍可能保持选中。
        internal bool IsEditingText
        {
            get
            {
                var selected = EventSystem.current?.currentSelectedGameObject;
                return selected != null && (selected.TryGetComponent<InputField>(out var field) && field.isFocused
                    || selected.TryGetComponent<TMP_InputField>(out var tmp) && tmp.isFocused);
            }
        }

        // 换层时清除旧指针和键盘焦点，沿用输入模块已有的回调延迟清理。
        internal void ResetPointers() => _PlayerInputModule.SuspendInput();

        private void _InitPlayerInput(EventSystem eventSystem)
        {
            _PlayerInputCanvasGroup = _RootNode.GetComponent<CanvasGroup>();
            _PlayerInputCanvasGroup.interactable = CanPlayerInput;
            _PlayerInputModule = eventSystem.gameObject.AddComponent<PlayerInputModule>();
            _PlayerInputModule.scrollDeltaPerTick = 1f;
            _PlayerInputModule.inputOverride = eventSystem.gameObject.AddComponent<PlayerTextInput>();
        }

        private void _UninitPlayerInput()
        {
            if (_PlayerInputModule != null)
            {
                _PlayerInputModule.Shutdown();
                UnityEngine.Object.Destroy(_PlayerInputModule.inputOverride);
                UnityEngine.Object.Destroy(_PlayerInputModule);
                _PlayerInputModule = null;
            }
            _PlayerInputCanvasGroup = null;
            _DisabledPlayerInputSources = 0;
            PlayerInputEnabledChanged = null;
        }
    }
}
