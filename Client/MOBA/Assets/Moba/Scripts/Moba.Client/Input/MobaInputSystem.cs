using System;
using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Framework;
using UnityEngine.InputSystem;

namespace Moba.Client
{
    /// <summary>每个会话持有一份动作副本，界面借用快捷键，战斗只启停 Battle 组。</summary>
    internal sealed class MobaInputSystem : GameplaySystem
    {
        private AssetLoadHandle _handle;
        internal PlayerInputActions Actions { get; private set; }
        internal InputAction SignIn => Actions.FindAction("Login/SignIn");
        internal InputAction Graphics => Actions.FindAction("Login/Graphics");
        internal InputAction Apply => Actions.FindAction("Graphics/Apply");
        internal InputAction Cancel => Actions.FindAction("Graphics/Cancel");
        internal InputAction Refresh => Actions.FindAction("Lobby/Refresh");
        internal InputAction PrevPage => Actions.FindAction("Lobby/PrevPage");
        internal InputAction NextPage => Actions.FindAction("Lobby/NextPage");
        internal InputAction ToggleReady => Actions.FindAction("Room/ToggleReady");
        internal InputAction Follow => Actions.FindAction("Battle/Follow");
        internal InputAction Pan => Actions.FindAction("Battle/Pan");
        internal InputAction Zoom => Actions.FindAction("Battle/Zoom");

        /// <summary>打开登录页之前加载动作，调试开关独立于各界面。</summary>
        public override void Initialize()
        {
            base.Initialize();
            _handle = AssetModule.Instance.LoadAssetAsync<InputActionAsset>("Moba/Asb/Input/MobaInputActions.inputactions");
            _handle.WaitForCompletion();
            if (!_handle.IsSuccess)
            {
                throw new InvalidOperationException("MOBA input actions load failed: " + _handle.Error);
            }
            Actions = InputModule.Instance.CreateActions(_handle.GetAsset<InputActionAsset>(), "Battle");
            Actions.BindGM("Debug/ToggleGM");
        }

        /// <summary>面板和战斗解除绑定后，先销毁副本再释放模板。</summary>
        public override void UnInitialize()
        {
            Actions?.Dispose();
            Actions = null;
            _handle?.Release();
            _handle = null;
            base.UnInitialize();
        }
    }
}
