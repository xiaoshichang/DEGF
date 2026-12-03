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
        private readonly List<BaseInputModule> _PendingInputModules = new List<BaseInputModule>();
        private readonly List<BaseInputModule> _PreviousInputModules = new List<BaseInputModule>();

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

        private void _InitPlayerInput(EventSystem eventSystem)
        {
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

        private void _UninitPlayerInput()
        {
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
