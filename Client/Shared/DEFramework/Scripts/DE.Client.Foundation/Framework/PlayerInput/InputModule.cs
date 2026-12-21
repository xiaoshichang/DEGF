using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.DE.Client.Framework
{
    /// <summary>Application 级输入模块；统一管理输入许可、焦点、鼠标捕获与业务动作实例。</summary>
    public sealed class InputModule
    {
        private readonly List<PlayerInputActions> _actions = new List<PlayerInputActions>();
        private readonly List<UIActionSet> _screens = new();
        private UIModule _uiModule;
        private bool _hasFocus;
        private bool _mouseLookEnabled;
        private CursorLockMode _previousCursorLock;
        private bool _previousCursorVisible;

        public static InputModule Instance { get; internal set; }
        private bool HasInput => _uiModule != null && _hasFocus && _uiModule.CanPlayerInput;
        public bool IsEditingText => _uiModule.IsEditingText;
        /// <summary>独占界面和文本编辑暂停玩法，普通 HUD 不接管输入。</summary>
        public bool CanReadInput => HasInput && _screens.Count == 0 && !IsEditingText;
        /// <summary>当前应用允许输入，并且仍持有锁定光标的鼠标捕获。</summary>
        public bool IsMouseLookEnabled => CanReadInput && _mouseLookEnabled && Cursor.lockState == CursorLockMode.Locked;

        /// <summary>在 UIModule 初始化后绑定统一输入许可，GameInstance 初始化前完成焦点订阅。</summary>
        /// <param name="uiModule">已经初始化的 UI 模块，用于接收全局输入许可变化。</param>
        public void Init(UIModule uiModule)
        {
            if (_uiModule != null)
            {
                throw new InvalidOperationException("InputModule is already initialized.");
            }
            _uiModule = uiModule ?? throw new ArgumentNullException(nameof(uiModule));
            _hasFocus = Application.isFocused;
            _uiModule.PlayerInputEnabledChanged += _OnInputEnabledChanged;
            Application.focusChanged += _OnFocusChanged;
        }

        /// <summary>创建独立动作副本并登记到应用输入模块，调用方负责在玩法清理时 Dispose。</summary>
        /// <param name="template">业务持有的动作配置资源；创建副本不会修改模板。</param>
        /// <returns>初始未启用的动作副本，业务通过 SetEnabled 设置自己的许可。</returns>
        /// <param name="gameplayMap">由业务指定的玩法动作组。</param>
        public PlayerInputActions CreateActions(InputActionAsset template, string gameplayMap = "Gameplay")
        {
            if (_uiModule == null)
            {
                throw new InvalidOperationException("InputModule must initialize before creating actions.");
            }
            var actions = new PlayerInputActions(template, gameplayMap, this);
            _actions.Add(actions);
            return actions;
        }

        internal void ToggleGM(InputAction.CallbackContext context)
        {
            if (HasInput && (_uiModule.GMInput.IsActive || !IsEditingText))
            {
                _uiModule.ToggleGM();
            }
        }

        internal void RemoveActions(PlayerInputActions actions) => _actions.Remove(actions);

        // 只有最上层界面接收操作。下层界面可在切换场景时提前销毁。
        internal void Push(UIActionSet screen)
        {
            // 网络回调可能在 GM 打开期间切换业务面板，保持调试层的输入优先级。
            if (_screens.Count > 0 && _screens[^1] == _uiModule.GMInput)
            {
                _screens.Insert(_screens.Count - 1, screen);
                return;
            }
            if (_screens.Count > 0)
            {
                _screens[^1].SetActive(false);
            }
            _screens.Add(screen);
            _uiModule.ResetPointers();
            _RefreshInputState();
        }

        internal void Remove(UIActionSet screen)
        {
            int index = _screens.IndexOf(screen);
            if (index < 0)
            {
                return;
            }
            _screens.RemoveAt(index);
            if (index == _screens.Count)
            {
                _uiModule.ResetPointers();
                _RefreshInputState();
            }
        }

        /// <summary>每帧先于玩法系统应用输入许可，窗口失焦或 UI 禁用时释放鼠标捕获。</summary>
        public void Update()
        {
            _RefreshInputState();
        }

        private void _OnInputEnabledChanged(bool enabled) => _RefreshInputState();

        private void _OnFocusChanged(bool focused)
        {
            _hasFocus = focused;
            _RefreshInputState();
        }

        private void _RefreshInputState()
        {
            if (_screens.Count > 0)
            {
                _screens[^1].SetActive(HasInput);
            }
            if (!CanReadInput)
            {
                SetMouseLookEnabled(false);
            }
            foreach (var actions in _actions)
            {
                actions.RefreshEnabled();
            }
        }

        /// <summary>捕获鼠标时锁定并隐藏指针，释放时恢复捕获前的光标状态。</summary>
        /// <param name="enabled">true 请求捕获且受应用许可约束；false 释放当前捕获。</param>
        public void SetMouseLookEnabled(bool enabled)
        {
            enabled = enabled && CanReadInput;
            if (enabled == _mouseLookEnabled)
            {
                return;
            }
            _mouseLookEnabled = enabled;
            if (enabled)
            {
                _previousCursorLock = Cursor.lockState;
                _previousCursorVisible = Cursor.visible;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            else
            {
                Cursor.lockState = _previousCursorLock;
                Cursor.visible = _previousCursorVisible;
            }
        }

        /// <summary>GameInstance 清理后释放剩余动作、恢复光标，再解除 UI 与焦点订阅。</summary>
        public void UnInit()
        {
            SetMouseLookEnabled(false);
            if (_screens.Count > 0)
            {
                _screens[^1].SetActive(false);
                _screens.Clear();
            }
            while (_actions.Count > 0)
            {
                _actions[_actions.Count - 1].Dispose();
            }
            Application.focusChanged -= _OnFocusChanged;
            if (_uiModule != null)
            {
                _uiModule.PlayerInputEnabledChanged -= _OnInputEnabledChanged;
                _uiModule = null;
            }
            _hasFocus = false;
        }
    }
}
