using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.DE.Client.Framework
{
    /// <summary>持有业务动作配置的运行时副本；应用输入许可由 InputModule 统一提供。</summary>
    public sealed class PlayerInputActions : IDisposable
    {
        private InputActionAsset _asset;
        private InputModule _module;
        private readonly InputActionMap _gameplay;
        private InputAction _toggleGM;

        /// <summary>玩法被界面、失焦或业务暂停时，立即释放持续操作。</summary>
        public event Action Cancelled;
        /// <summary>调用方设置的业务许可，与 InputModule 的应用许可共同决定动作是否可读。</summary>
        private bool _enabled;

        /// <summary>动作副本存活且业务和应用均允许输入时可读；禁用或释放后查询返回零或 false。</summary>
        public bool CanReadInput => _asset != null && _enabled && _module.CanReadInput;

        /// <summary>由应用输入系统创建动作副本；资源模板始终由调用方管理。</summary>
        /// <param name="template">用于复制的业务动作配置。</param>
        /// <param name="gameplayMap">只由玩法许可控制的动作组名称。</param>
        /// <param name="module">登记并管理本动作副本的应用输入模块。</param>
        internal PlayerInputActions(InputActionAsset template, string gameplayMap, InputModule module)
        {
            if (template == null)
            {
                throw new ArgumentNullException(nameof(template));
            }
            _module = module;
            _asset = UnityEngine.Object.Instantiate(template);
            _asset.Disable();
            _gameplay = _asset.FindActionMap(gameplayMap);
            if (_gameplay == null)
            {
                UnityEngine.Object.Destroy(_asset);
                throw new ArgumentException($"Missing gameplay map: {gameplayMap}", nameof(gameplayMap));
            }
        }

        /// <summary>界面借用会话的动作，资源由本实例统一释放。</summary>
        public InputAction FindAction(string path) => _asset.FindAction(path, true);

        /// <summary>调试开关独立于玩法和界面动作，由各项目指定绑定。</summary>
        public void BindGM(string path)
        {
            _toggleGM = FindAction(path);
            _toggleGM.performed += _module.ToggleGM;
            _toggleGM.Enable();
        }

        /// <summary>读取二维动作值；禁用时统一返回零。</summary>
        /// <param name="actionPath">配置中的动作路径，使用 Map/Action 格式。</param>
        public Vector2 ReadVector2(string actionPath) => CanReadInput
            ? _asset.FindAction(actionPath, true).ReadValue<Vector2>() : Vector2.zero;

        /// <summary>查询动作是否持续按下；禁用时返回 false。</summary>
        /// <param name="actionPath">配置中的动作路径，使用 Map/Action 格式。</param>
        public bool IsPressed(string actionPath) => CanReadInput && _asset.FindAction(actionPath, true).IsPressed();
        /// <summary>查询动作是否在本帧按下；禁用期间的按下事件不会补发。</summary>
        /// <param name="actionPath">配置中的动作路径，使用 Map/Action 格式。</param>
        public bool WasPressedThisFrame(string actionPath) => CanReadInput && _asset.FindAction(actionPath, true).WasPressedThisFrame();

        /// <summary>只设置业务许可；动作是否启用还受应用输入系统的许可约束。</summary>
        /// <param name="enabled">业务是否允许输入；不改变 UI 许可或窗口焦点。</param>
        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            RefreshEnabled();
        }

        internal void RefreshEnabled()
        {
            if (_asset == null)
            {
                return;
            }
            if (CanReadInput)
            {
                _gameplay.Enable();
            }
            else if (_gameplay.enabled)
            {
                _gameplay.Disable();
                Cancelled?.Invoke();
            }
        }

        /// <summary>先停止并销毁动作副本，再从应用输入系统注销；可重复清理。</summary>
        public void Dispose()
        {
            if (_asset != null)
            {
                SetEnabled(false);
                if (_toggleGM != null)
                {
                    _toggleGM.performed -= _module.ToggleGM;
                }
                _asset.Disable();
                UnityEngine.Object.Destroy(_asset);
                _asset = null;
            }
            _module?.RemoveActions(this);
            _module = null;
        }
    }
}
