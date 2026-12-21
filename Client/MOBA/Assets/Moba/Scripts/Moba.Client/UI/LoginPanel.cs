using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using System;
using TMPro;
using UnityEngine.UI;

namespace Moba.Client
{
    [PanelMeta("Moba/Asb/UI/LoginPanel.prefab")]
    public sealed class LoginPanel : PanelBase
    {
        private PanelLayout _layout;
        private TMP_InputField _address;
        private TMP_InputField _account;
        private TMP_InputField _password;
        private Button _login;

        protected override void Bind()
        {
            _layout = PanelLayout.Attach(gameObject);
            var actions = gameObject.AddComponent<UIActionSet>();
            var input = GameInstance.Instance.GetGameSystem<MobaInputSystem>();
            GraphicsDialog.Bind(_layout, actions, input);
            _address = _layout.Find<TMP_InputField>("LoginAddress");
            _address.SetTextWithoutNotify(AuthModule.Instance.LoginUrl);
            _account = _layout.Find<TMP_InputField>("Account");
            _password = _layout.Find<TMP_InputField>("Password");
            _password.contentType = TMP_InputField.ContentType.Password;
            _login = _layout.Find<Button>("Login");
            actions.Bind(input.SignIn, _login, Login);
            _password.onSubmit.AddListener(_ => Login());
        }

        protected override void OnShow(object arg)
        {
            _layout.Status.text = AuthModule.Instance.LastLogoutResult is { Confirmed: false } result ? result.Reason : string.Empty;
            _address.interactable = _login.interactable = !AuthModule.Instance.IsBusy;
        }

        protected override void OnHide() { }

        // 简写地址沿用场景的协议、端口和鉴权路径，完整 URL 则直接交给鉴权模块。
        private static string LoginAddress(string text, string defaultUrl)
        {
            var value = text.Trim();
            if (value.Length == 0 || value == defaultUrl)
            {
                return null;
            }
            if (value.Contains("://"))
            {
                return value;
            }
            var endpoint = new Uri(defaultUrl);
            if (!value.Contains(':'))
            {
                value += ":" + endpoint.Port;
            }
            return endpoint.Scheme + "://" + value + endpoint.PathAndQuery;
        }

        private void Login()
        {
            if (!_login.interactable)
            {
                return;
            }
            string address = LoginAddress(_address.text, AuthModule.Instance.LoginUrl);
            _address.SetTextWithoutNotify(address ?? AuthModule.Instance.LoginUrl);
            _address.interactable = _login.interactable = false;
            AuthModule.Instance.Login(_account.text, _password.text,
                onStateChanged: state => _layout.Status.text = state switch
                {
                    AuthState.HttpAuthenticating => "Signing in...",
                    AuthState.KcpConnecting or AuthState.HandShaking => "Connecting...",
                    AuthState.LoggingIn => "Loading player data...",
                    _ => string.Empty,
                },
                onSucceeded: _ => UIModule.Instance.PushPanel<LobbyPanel>(),
                onFailed: error =>
                {
                    _layout.Status.text = error;
                    _address.interactable = _login.interactable = true;
                },
                loginUrlOverride: address);
            _password.text = string.Empty;
        }
    }
}
