using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Assets.Scripts.DE.Client.UI
{
    public partial class UIManager
    {
        private ulong _DisabledPlayerInputSources;
        private PlayerInputModule _PlayerInputModule;
        private CanvasGroup _PlayerInputCanvasGroup;
        private bool _PlayerMouseLookEnabled;
        private CursorLockMode _PreviousPlayerCursorLock;
        private bool _PreviousPlayerCursorVisible;
        private readonly List<BaseInputModule> _PendingInputModules = new List<BaseInputModule>();
        private readonly List<BaseInputModule> _PreviousInputModules = new List<BaseInputModule>();

        /// <summary>所有 source 均允许时才允许输入；由底层输入模块统一检查，业务消费经过筛选的输入。</summary>
        public bool CanPlayerInput => _DisabledPlayerInputSources == 0;

        /// <summary>聚合输入许可改变时通知其他底层输入模块清理持续输入状态；与 Loading、转场生命周期无绑定。</summary>
        public event Action<bool> PlayerInputEnabledChanged;

        /// <summary>玩法输入只在 UI 已初始化、允许输入且窗口有焦点时读取设备；UI 自身仍由 EventSystem 处理。</summary>
        public bool CanReadPlayerInput => _RootNode != null && CanPlayerInput && Application.isFocused;

        public bool GetPlayerKey(KeyCode key) => CanReadPlayerInput && Input.GetKey(key);
        public bool GetPlayerKeyDown(KeyCode key) => CanReadPlayerInput && Input.GetKeyDown(key);
        public bool GetPlayerKeyUp(KeyCode key) => CanReadPlayerInput && Input.GetKeyUp(key);

        public bool IsPlayerMouseLookEnabled => _PlayerMouseLookEnabled && Cursor.lockState == CursorLockMode.Locked;

        /// <summary>相对鼠标位移不乘 deltaTime，Mouse X / Y 使用工程 InputManager 的轴配置。</summary>
        public bool TryGetPlayerMouseDelta(out Vector2 delta)
        {
            delta = default;
            if (!CanReadPlayerInput || !Input.mousePresent)
            {
                return false;
            }
            delta = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
            return true;
        }

        /// <summary>读取滚轮本帧增量；正 Y 表示向前滚动，不乘 deltaTime。</summary>
        public bool TryGetPlayerMouseScrollDelta(out Vector2 delta)
        {
            delta = default;
            if (!CanReadPlayerInput || !Input.mousePresent)
            {
                return false;
            }
            delta = Input.mouseScrollDelta;
            return true;
        }

        /// <summary>玩法转向期间锁定并隐藏指针；结束时恢复获取控制前的状态。</summary>
        public void SetPlayerMouseLookEnabled(bool enabled)
        {
            enabled = enabled && CanReadPlayerInput;
            if (enabled == _PlayerMouseLookEnabled)
            {
                return;
            }
            _PlayerMouseLookEnabled = enabled;
            if (enabled)
            {
                _PreviousPlayerCursorLock = Cursor.lockState;
                _PreviousPlayerCursorVisible = Cursor.visible;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            else
            {
                Cursor.lockState = _PreviousPlayerCursorLock;
                Cursor.visible = _PreviousPlayerCursorVisible;
            }
        }

        /// <summary>禁止输入时不返回伪造的屏幕原点，调用方应跳过本帧指针操作。</summary>
        public bool TryGetPlayerMousePosition(out Vector2 position)
        {
            position = default;
            if (!CanReadPlayerInput || !Input.mousePresent)
            {
                return false;
            }
            position = Input.mousePosition;
            return true;
        }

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
                SetPlayerMouseLookEnabled(false);
                _PlayerInputModule?.SuspendInput();
            }
            PlayerInputEnabledChanged?.Invoke(CanPlayerInput);
        }

        private void _InitPlayerInput(EventSystem eventSystem)
        {
            Application.focusChanged += _OnPlayerInputFocusChanged;
            _PlayerInputCanvasGroup = _RootNode.GetComponent<CanvasGroup>();
            _PlayerInputCanvasGroup.interactable = CanPlayerInput;

            StandaloneInputModule previousStandalone = null;
            foreach (var module in eventSystem.GetComponents<BaseInputModule>())
            {
                if (!module.enabled)
                {
                    continue;
                }
                if (module is StandaloneInputModule standalone)
                {
                    previousStandalone = standalone;
                }
                // Awake 期间场景模块的 OnEnable 可能尚未运行，此处仅记录，Start 时再接管。
                _PendingInputModules.Add(module);
            }

            _PlayerInputModule = eventSystem.gameObject.AddComponent<PlayerInputModule>();
            if (previousStandalone != null)
            {
                _PlayerInputModule.horizontalAxis = previousStandalone.horizontalAxis;
                _PlayerInputModule.verticalAxis = previousStandalone.verticalAxis;
                _PlayerInputModule.submitButton = previousStandalone.submitButton;
                _PlayerInputModule.cancelButton = previousStandalone.cancelButton;
                _PlayerInputModule.inputActionsPerSecond = previousStandalone.inputActionsPerSecond;
                _PlayerInputModule.repeatDelay = previousStandalone.repeatDelay;
                // 保留已有场景仍可序列化的旧版强制激活配置。
#pragma warning disable CS0618
                _PlayerInputModule.forceModuleActive = previousStandalone.forceModuleActive;
#pragma warning restore CS0618
                _PlayerInputModule.inputOverride = previousStandalone.inputOverride;
            }
            _PlayerInputModule.Bind(this);
        }

        internal void TakeOverPlayerInput(PlayerInputModule requester, EventSystem eventSystem)
        {
            if (!ReferenceEquals(_PlayerInputModule, requester) || eventSystem == null)
            {
                return;
            }
            var pending = new List<BaseInputModule>(_PendingInputModules);
            _PendingInputModules.Clear();
            foreach (var module in pending)
            {
                if (!ReferenceEquals(_PlayerInputModule, requester) || eventSystem == null)
                {
                    return;
                }
                if (module == null || !module.enabled)
                {
                    continue;
                }
                if (ReferenceEquals(eventSystem.currentInputModule, module))
                {
                    // 只有已经激活的模块需要撤销输入状态；未激活模块无需 DeactivateModule。
                    module.DeactivateModule();
                    if (!ReferenceEquals(_PlayerInputModule, requester) || eventSystem == null)
                    {
                        return;
                    }
                }
                if (module != null && module.enabled)
                {
                    _PreviousInputModules.Add(module);
                    module.enabled = false;
                }
            }
        }

        private void _OnPlayerInputFocusChanged(bool focused)
        {
            if (!focused)
            {
                // 失焦时游戏 Update 可能暂停，直接通过应用事件释放指针。
                SetPlayerMouseLookEnabled(false);
            }
        }

        private void _UninitPlayerInput()
        {
            Application.focusChanged -= _OnPlayerInputFocusChanged;
            SetPlayerMouseLookEnabled(false);
            var playerInputModule = _PlayerInputModule;
            _PlayerInputModule = null;
            var previous = new List<BaseInputModule>(_PreviousInputModules);
            _PreviousInputModules.Clear();
            _PendingInputModules.Clear();
            if (playerInputModule != null)
            {
                playerInputModule.Bind(null);
                playerInputModule.SuspendInput();
                playerInputModule.enabled = false;
                UnityEngine.Object.Destroy(playerInputModule);
            }
            foreach (var module in previous)
            {
                if (module != null)
                {
                    module.enabled = true;
                }
            }
            _PlayerInputCanvasGroup = null;
            _DisabledPlayerInputSources = 0;
            PlayerInputEnabledChanged = null;
        }
    }
}
