using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Core;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using Assets.Scripts.Demo.Client.Entities;
using DE.Client.Entities;
using DE.Share.DataFramework;
using Demo.Share.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.Demo.Client.UI
{
    [PanelMeta("Demo/Asb/UI/Main/MainPanel.prefab")]
    public class MainPanel : PanelBase
    {
        private TMP_Text _playerName;
        private Image _avatarIcon;
        private AssetLoadHandle _iconHandle;
        private ClientPlayerAvatarEntity _boundAvatar;
        private bool _visible;
        private Button _logoutButton;
        private TMP_Text _logoutCaption;
        private TMP_Text _logoutStatus;

        protected override void Bind()
        {
            _playerName = UIUtils.FindChildComponent<TMP_Text>(transform, "PlayerName");
            _avatarIcon = UIUtils.FindChildComponent<Image>(transform, "AvatarIcon");
            _CreateLogoutControl();
        }

        protected override void OnShow(object arg)
        {
            _visible = true;
            if (AuthSystem.Instance != null)
            {
                AuthSystem.Instance.AvatarUpdated -= _OnAvatarUpdated;
                AuthSystem.Instance.AvatarUpdated += _OnAvatarUpdated;
                AuthSystem.Instance.LogoutUpdated -= _OnLogoutUpdated;
                AuthSystem.Instance.LogoutUpdated += _OnLogoutUpdated;
            }
            _RefreshPlayerIdentity(arg as AuthAccountInfo ?? AuthSystem.Instance?.CurrentAccountInfo);
            _OnLogoutUpdated(null);
        }

        private void _CreateLogoutControl()
        {
            var node = new GameObject("LogoutButton", typeof(RectTransform), typeof(Image), typeof(Button));
            node.transform.SetParent(transform, false);
            var rect = (RectTransform)node.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(1, 1);
            rect.pivot = new Vector2(1, 1);
            rect.anchoredPosition = new Vector2(-24, -24);
            rect.sizeDelta = new Vector2(180, 44);
            node.GetComponent<Image>().color = new Color(0.15f, 0.2f, 0.28f, 0.95f);
            _logoutButton = node.GetComponent<Button>();
            _logoutButton.onClick.AddListener(() => AuthSystem.Instance?.Logout());
            _logoutCaption = _CreateLogoutText("Caption", node.transform, 20);
            _logoutCaption.alignment = TextAlignmentOptions.Center;
            var captionRect = _logoutCaption.rectTransform;
            captionRect.anchorMin = Vector2.zero;
            captionRect.anchorMax = Vector2.one;
            captionRect.offsetMin = captionRect.offsetMax = Vector2.zero;
            _logoutStatus = _CreateLogoutText("LogoutStatus", transform, 18);
            var statusRect = _logoutStatus.rectTransform;
            statusRect.anchorMin = statusRect.anchorMax = Vector2.one;
            statusRect.pivot = Vector2.one;
            statusRect.anchoredPosition = new Vector2(-24, -76);
            statusRect.sizeDelta = new Vector2(380, 100);
            _logoutStatus.alignment = TextAlignmentOptions.TopRight;
        }

        private static TMP_Text _CreateLogoutText(string name, Transform parent, float fontSize)
        {
            var node = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            node.transform.SetParent(parent, false);
            var text = node.GetComponent<TextMeshProUGUI>();
            text.fontSize = fontSize;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }

        private void _OnLogoutUpdated(LogoutResult result)
        {
            if (!_visible)
            {
                return;
            }
            bool loggingOut = AuthSystem.Instance?.State == AuthState.LoggingOut;
            _logoutCaption.text = loggingOut ? "Retry logout" : "Logout";
            _logoutStatus.text = result?.Reason ?? string.Empty;
            _logoutButton.interactable = AuthSystem.Instance?.IsAuthenticated == true || loggingOut;
        }

        protected override void OnHide()
        {
            _visible = false;
            _Unsubscribe();
            _ReleaseIcon();
            _boundAvatar = null;
        }

        private void _OnAvatarUpdated(AuthAccountInfo accountInfo)
        {
            // 此通知也随普通属性 Patch/RPC 触发，身份固定时只处理本人对象的重新绑定。
            if (_visible && !ReferenceEquals(_boundAvatar, accountInfo?.Avatar))
            {
                _RefreshPlayerIdentity(accountInfo);
            }
        }

        private void _RefreshPlayerIdentity(AuthAccountInfo accountInfo)
        {
            _ReleaseIcon();
            _boundAvatar = accountInfo?.Avatar;
            var basicInfo = accountInfo?.Avatar?.GetComponent<ClientAvatarBasicInfoComponent>();
            _playerName.text = basicInfo == null ? "--" : basicInfo.Name;
            if (!_visible || basicInfo == null)
            {
                return;
            }

            // 身份信息在本阶段固定，显示面板或本人重新绑定时读取一次配置。
            var character = DataRuntime.GetTable<CharacterDataTable>().GetRow(DataTableKey.FromInt32(basicInfo.CharacterID));
            _iconHandle = AssetManager.Instance.LoadAssetAsync<UnityEngine.Sprite>(character.IconPath);
            _iconHandle.RegisterCompleted(handle =>
            {
                if (this == null || !_visible || !ReferenceEquals(_iconHandle, handle))
                {
                    return;
                }
                if (!handle.IsSuccess)
                {
                    DELogger.Error("MainPanel", "Failed to load character icon: " + handle.Error);
                    return;
                }
                _avatarIcon.sprite = handle.GetAsset<UnityEngine.Sprite>();
                _avatarIcon.enabled = true;
            });
        }

        private void _ReleaseIcon()
        {
            var handle = _iconHandle;
            _iconHandle = null;
            if (_avatarIcon != null)
            {
                _avatarIcon.sprite = null;
                _avatarIcon.enabled = false;
            }
            handle?.Release();
        }

        private void _Unsubscribe()
        {
            if (AuthSystem.Instance != null)
            {
                AuthSystem.Instance.AvatarUpdated -= _OnAvatarUpdated;
                AuthSystem.Instance.LogoutUpdated -= _OnLogoutUpdated;
            }
        }

        private void OnDestroy()
        {
            _visible = false;
            _Unsubscribe();
            _ReleaseIcon();
            _boundAvatar = null;
        }
    }
}
