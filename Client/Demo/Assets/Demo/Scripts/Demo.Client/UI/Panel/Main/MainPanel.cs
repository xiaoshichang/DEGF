using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Core;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using Assets.Scripts.Demo.Client.Entities;
using DE.Client.Entities;
using DE.Share.DataFramework;
using Demo.Share.Data;
using TMPro;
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

        protected override void Bind()
        {
            _playerName = UIUtils.FindChildComponent<TMP_Text>(transform, "PlayerName");
            _avatarIcon = UIUtils.FindChildComponent<Image>(transform, "AvatarIcon");
        }

        protected override void OnShow(object arg)
        {
            _visible = true;
            if (AuthSystem.Instance != null)
            {
                AuthSystem.Instance.AvatarUpdated -= _OnAvatarUpdated;
                AuthSystem.Instance.AvatarUpdated += _OnAvatarUpdated;
            }
            _RefreshPlayerIdentity(arg as AuthAccountInfo ?? AuthSystem.Instance?.CurrentAccountInfo);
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
