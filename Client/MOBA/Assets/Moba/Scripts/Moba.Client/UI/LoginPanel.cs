using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using TMPro;
using UnityEngine.UI;

namespace Moba.Client
{
    [PanelMeta("Moba/Asb/UI/LoginPanel.prefab")]
    public sealed class LoginPanel : MobaPanel
    {
        private TMP_InputField _account;
        private TMP_InputField _password;
        private Button _login;

        protected override void Bind()
        {
            base.Bind();
            _account = Find<TMP_InputField>("Account");
            _password = Find<TMP_InputField>("Password");
            _password.contentType = TMP_InputField.ContentType.Password;
            _login = Find<Button>("Login");
            _login.onClick.AddListener(Login);
            _password.onSubmit.AddListener(_ => Login());
        }

        protected override void OnShow(object arg)
        {
            base.OnShow(arg);
            Status.text = AuthModule.Instance.LastLogoutResult is { Confirmed: false } result ? result.Reason : string.Empty;
            _login.interactable = !AuthModule.Instance.IsBusy;
        }

        private void Login()
        {
            if (!_login.interactable)
            {
                return;
            }
            _login.interactable = false;
            AuthModule.Instance.Login(_account.text, _password.text,
                onStateChanged: state => Status.text = state switch
                {
                    AuthState.HttpAuthenticating => "Signing in...",
                    AuthState.KcpConnecting or AuthState.HandShaking => "Connecting...",
                    AuthState.LoggingIn => "Loading player data...",
                    _ => string.Empty,
                },
                onSucceeded: _ => UIModule.Instance.PushPanel<LobbyPanel>(),
                onFailed: error =>
                {
                    Status.text = error;
                    _login.interactable = true;
                });
            _password.text = string.Empty;
        }
    }
}
