using Assets.Scripts.DE.Client.Core;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.Demo.Client.UI
{
    [PanelMeta("Demo/Asb/UI/Login/LoginPanel.prefab")]
    public class LoginPanel : PanelBase
    {
        protected override void Bind()
        {
            gameObject.AddComponent<UIActionSet>();
            _AccountInputField = UIUtils.FindChildComponent<TMP_InputField>(transform, "AccountInputField");
            _PasswordInputField = UIUtils.FindChildComponent<TMP_InputField>(transform, "PasswordInputField");
            _LoginButton = UIUtils.FindChildComponent<Button>(transform, "Button");

            if (_AccountInputField == null || _PasswordInputField == null || _LoginButton == null)
            {
                DELogger.Error("LoginPanel", "Bind failed because login UI components are missing.");
                return;
            }

            _CreateGraphicsControls();
            _LoginButton.onClick.AddListener(_OnLoginButtonClicked);
            var statusNode = new GameObject("LoginStatus", typeof(RectTransform), typeof(TextMeshProUGUI));
            statusNode.transform.SetParent(transform, false);
            _StatusText = statusNode.GetComponent<TextMeshProUGUI>();
            _StatusText.fontSize = 20;
            _StatusText.alignment = TextAlignmentOptions.Bottom;
            _StatusText.raycastTarget = false;
            var statusRect = _StatusText.rectTransform;
            statusRect.anchorMin = new Vector2(0.1f, 0.02f);
            statusRect.anchorMax = new Vector2(0.9f, 0.16f);
            statusRect.offsetMin = statusRect.offsetMax = Vector2.zero;
        }

        private void _CreateGraphicsControls()
        {
            var quality = QualityModule.Instance;
            var rates = quality.FrameRates.ToList();

            Button CreateButton(string name, float x, float width)
            {
                var button = Instantiate(_LoginButton, transform);
                button.name = name;
                var rect = (RectTransform)button.transform;
                rect.anchoredPosition = new Vector2(x, -380);
                rect.sizeDelta = new Vector2(width, 56);
                return button;
            }

            var level = CreateButton("Quality", 156, 240);
            var fps = CreateButton("FrameRate", 398, 212);
            var reset = CreateButton("Recommended", 616, 192);
            reset.GetComponentInChildren<TMP_Text>().text = "Recommended";

            void Refresh()
            {
                var current = quality.Current;
                level.GetComponentInChildren<TMP_Text>().text = $"Quality: {current.Level}";
                fps.GetComponentInChildren<TMP_Text>().text = current.Fps == 0 ? "VSync" : $"{current.Fps} FPS";
            }

            level.onClick.AddListener(() =>
            {
                var current = quality.Current;
                var next = current.Level == GraphicsLevel.Ultra ? GraphicsLevel.Low : current.Level + 1;
                quality.Apply(next, current.Fps);
                Refresh();
            });
            fps.onClick.AddListener(() =>
            {
                var current = quality.Current;
                int next = (rates.IndexOf(current.Fps) + 1) % rates.Count;
                quality.Apply(current.Level, rates[next]);
                Refresh();
            });
            reset.onClick.AddListener(() =>
            {
                quality.Reset();
                Refresh();
            });
            Refresh();
        }

        protected override void OnShow(object arg)
        {
            _AccountInputField.text = "xiao";
            _PasswordInputField.text = "pass";
            _StatusText.text = AuthModule.Instance?.LastLogoutResult?.Reason ?? string.Empty;
            _RefreshLoginButton();

        }

        protected override void OnHide()
        {
        }

        private void _OnLoginButtonClicked()
        {
            if (AuthModule.Instance == null)
            {
                DELogger.Error("LoginPanel", "Login failed because AuthModule is not initialized.");
                return;
            }

            var account = _AccountInputField == null ? string.Empty : _AccountInputField.text;
            var password = _PasswordInputField == null ? string.Empty : _PasswordInputField.text;
            _StatusText.text = string.Empty;
            AuthModule.Instance.Login(account, password, _OnLoginStateChanged, _OnLoginSucceeded, _OnLoginFailed);
        }

        private void _RefreshLoginButton()
        {
            if (_LoginButton == null || AuthModule.Instance == null)
            {
                return;
            }

            _LoginButton.interactable = !AuthModule.Instance.IsBusy;
        }

        private void _OnLoginStateChanged(AuthState state)
        {
            _RefreshLoginButton();
        }

        private void _OnLoginSucceeded(AuthAccountInfo accountInfo)
        {
            _RefreshLoginButton();
            UIModule.Instance.PushPanel<MainPanel>(accountInfo);
        }

        private void _OnLoginFailed(string message)
        {
            _RefreshLoginButton();
            _StatusText.text = message;
            DELogger.Error("LoginPanel", message);
        }


        private TMP_InputField _AccountInputField;
        private TMP_InputField _PasswordInputField;
        private Button _LoginButton;
        private TMP_Text _StatusText;
    }
}
