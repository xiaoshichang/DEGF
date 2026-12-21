using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Core;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using Assets.Scripts.Demo.Client.Entities;
using DE.Client.Entities;
using DE.Share.DataFramework;
using Demo.Share.Data;
using DE.Share.Data;
using System.Linq;
using Demo.Client.GameplaySystems.SpaceScene;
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
        private ClientPlayerAvatar _boundAvatar;
        private bool _visible;
        private Button _logoutButton;
        private TMP_Text _logoutCaption;
        private TMP_Text _logoutStatus;
        private Button _mapButton;
        private GameObject _mapList;
        private RectTransform _mapContent;
        private GameInstance _game;

        protected override void Bind()
        {
            _playerName = UIUtils.FindChildComponent<TMP_Text>(transform, "PlayerName");
            _avatarIcon = UIUtils.FindChildComponent<Image>(transform, "AvatarIcon");
            _CreateLogoutControl();
            _CreateMapControl();
        }

        protected override void OnShow(object arg)
        {
            _visible = true;
            _game = GameInstance.Instance;
            _game.CurrentSpaceChanged -= _OnCurrentSpaceChanged;
            _game.CurrentSpaceChanged += _OnCurrentSpaceChanged;
            if (AuthModule.Instance != null)
            {
                AuthModule.Instance.AvatarUpdated -= _OnAvatarUpdated;
                AuthModule.Instance.AvatarUpdated += _OnAvatarUpdated;
                AuthModule.Instance.LogoutUpdated -= _OnLogoutUpdated;
                AuthModule.Instance.LogoutUpdated += _OnLogoutUpdated;
            }
            _RefreshPlayerIdentity(arg as AuthAccountInfo ?? AuthModule.Instance?.CurrentAccountInfo);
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
            _logoutButton.onClick.AddListener(() => AuthModule.Instance?.Logout());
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
            bool loggingOut = AuthModule.Instance?.State == AuthState.LoggingOut;
            _logoutCaption.text = loggingOut ? "Retry logout" : "Logout";
            _logoutStatus.text = result?.Reason ?? string.Empty;
            _logoutButton.interactable = AuthModule.Instance?.IsAuthenticated == true || loggingOut;
            _mapButton.interactable = !loggingOut && _game?.GetGameSystem<SpaceSceneSystem>()?.LoadingSubSystem?.CanTeleport == true;
            if (loggingOut)
            {
                _mapList.SetActive(false);
            }
        }

        private void _CreateMapControl()
        {
            _mapButton = _CreateMapButton("MapButton", transform, "Map");
            var rect = (RectTransform)_mapButton.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-216, -24);
            rect.sizeDelta = new Vector2(180, 44);
            _mapButton.onClick.AddListener(() =>
            {
                _RefreshMap();
                _mapList.SetActive(true);
            });

            // 全屏透明背景接住列表外的点击，关闭时不会同时触发 HUD。
            _mapList = new GameObject("MapOverlay", typeof(RectTransform), typeof(Image), typeof(Button));
            _mapList.SetActive(false);
            _mapList.transform.SetParent(transform, false);
            _mapList.AddComponent<UIActionSet>();
            _mapList.GetComponent<Image>().color = Color.clear;
            _mapList.GetComponent<Button>().onClick.AddListener(() => _mapList.SetActive(false));
            rect = (RectTransform)_mapList.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;

            var list = new GameObject("MapList", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            list.transform.SetParent(rect, false);
            rect = (RectTransform)list.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-216, -76);
            rect.sizeDelta = new Vector2(480, 420);
            list.GetComponent<Image>().color = new Color(0.08f, 0.12f, 0.18f, 0.98f);
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
            viewport.transform.SetParent(rect, false);
            var viewportRect = (RectTransform)viewport.transform;
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = new Vector2(8, 8);
            viewportRect.offsetMax = new Vector2(-8, -8);
            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport.transform, false);
            _mapContent = (RectTransform)content.transform;
            _mapContent.anchorMin = new Vector2(0, 1);
            _mapContent.anchorMax = Vector2.one;
            _mapContent.pivot = new Vector2(0.5f, 1);
            _mapContent.sizeDelta = Vector2.zero;
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 6;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = list.GetComponent<ScrollRect>();
            scroll.viewport = viewportRect;
            scroll.content = _mapContent;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
        }

        private static Button _CreateMapButton(string name, Transform parent, string caption)
        {
            var node = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            node.transform.SetParent(parent, false);
            node.GetComponent<Image>().color = new Color(0.15f, 0.2f, 0.28f, 0.95f);
            var text = _CreateLogoutText("Caption", node.transform, 20);
            text.text = caption;
            text.alignment = TextAlignmentOptions.Center;
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            return node.GetComponent<Button>();
        }

        private void _RefreshMap()
        {
            foreach (Transform child in _mapContent)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            int current = _game?.CurrentSpaceEntity?.SpaceNo ?? 0;
            foreach (var space in DataRuntime.GetTable<SpaceDataTable>().GetRows().OrderBy(row => row.Id.AsInt32()))
            {
                int spaceNo = space.Id.AsInt32();
                bool isCurrent = spaceNo == current;
                var button = _CreateMapButton("Space" + spaceNo, _mapContent,
                    $"{spaceNo}  {space.Name}" + (isCurrent ? "  [Current]" : string.Empty));
                button.gameObject.AddComponent<LayoutElement>().preferredHeight = 48;
                button.interactable = !isCurrent;
                button.onClick.AddListener(() =>
                {
                    if (_game.GetGameSystem<SpaceSceneSystem>().LoadingSubSystem.Teleport(spaceNo))
                    {
                        _mapList.SetActive(false);
                    }
                    else
                    {
                        _logoutStatus.text = "Unable to request teleport.";
                    }
                });
            }
            _mapContent.anchoredPosition = Vector2.zero;
        }

        private void _OnCurrentSpaceChanged(ClientSpace space)
        {
            _mapList.SetActive(false);
        }

        private void Update()
        {
            if (_visible)
            {
                _mapButton.interactable = _game?.GetGameSystem<SpaceSceneSystem>()?.LoadingSubSystem?.CanTeleport == true;
            }
        }

        private void _OnSpaceEnterFailed(string error)
        {
            _logoutStatus.text = error;
        }

        protected override void OnHide()
        {
            _visible = false;
            _mapList.SetActive(false);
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
            if (_boundAvatar != null)
            {
                _boundAvatar.SpaceEnterFailed -= _OnSpaceEnterFailed;
            }
            _boundAvatar = accountInfo?.Avatar;
            if (_boundAvatar != null)
            {
                _boundAvatar.SpaceEnterFailed += _OnSpaceEnterFailed;
            }
            var basicInfo = accountInfo?.Avatar?.GetComponent<ClientAvatarBasicInfoComponent>();
            _playerName.text = basicInfo == null ? "--" : basicInfo.Name;
            if (!_visible || basicInfo == null)
            {
                return;
            }

            // 身份信息在本阶段固定，显示面板或本人重新绑定时读取一次配置。
            var character = DataRuntime.GetTable<CharacterDataTable>().GetRow(DataTableKey.FromInt32(basicInfo.CharacterID));
            _iconHandle = AssetModule.Instance.LoadAssetAsync<UnityEngine.Sprite>(character.IconPath);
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
            if (_game != null)
            {
                _game.CurrentSpaceChanged -= _OnCurrentSpaceChanged;
                _game = null;
            }
            if (_boundAvatar != null)
            {
                _boundAvatar.SpaceEnterFailed -= _OnSpaceEnterFailed;
            }
            if (AuthModule.Instance != null)
            {
                AuthModule.Instance.AvatarUpdated -= _OnAvatarUpdated;
                AuthModule.Instance.LogoutUpdated -= _OnLogoutUpdated;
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
