using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Moba.Client.RoomActions;

namespace Moba.Client
{
    [PanelMeta("Moba/Asb/UI/LobbyPanel.prefab")]
    public sealed class LobbyPanel : PanelBase
    {
        private PanelLayout _layout;
        private const int PageSize = 7;
        private readonly Button[] _rows = new Button[PageSize];
        private RoomSummary[] _rooms;
        private TMP_InputField _roomName;
        private TMP_InputField _playerName;
        private Button _rename;
        private string _savedName;
        private int _page;
        private bool _waitingForWorld;

        protected override void Bind()
        {
            _layout = PanelLayout.Attach(gameObject);
            var actions = gameObject.AddComponent<UIActionSet>();
            GraphicsDialog.Bind(_layout, actions);
            _roomName = _layout.Find<TMP_InputField>("RoomName");
            BindRename(actions);
            actions.Bind("Logout", _layout.Find<Button>("Logout"), () => AuthModule.Instance.Logout());
            actions.Bind("Create", _layout.Find<Button>("Create"), () => Send(_layout.Status, "CreateRoom", _roomName.text));
            actions.Bind("Refresh", _layout.Find<Button>("Refresh"), () => Send(_layout.Status, "RequestRoomList"), "<Keyboard>/f5");
            actions.Bind("Prev", _layout.Find<Button>("Prev"), () => ShowPage(_page - 1), "<Keyboard>/pageUp");
            actions.Bind("Next", _layout.Find<Button>("Next"), () => ShowPage(_page + 1), "<Keyboard>/pageDown");
            var first = _layout.Find<Button>("RoomRow");
            for (int i = 0; i < _rows.Length; ++i)
            {
                int row = i;
                var button = i == 0 ? first : Instantiate(first, _layout.Body);
                ((RectTransform)button.transform).anchoredPosition = ((RectTransform)first.transform).anchoredPosition + Vector2.down * (i * 78);
                actions.Bind("JoinRoom", button, () => Send(_layout.Status, "JoinRoom", _rooms[_page * PageSize + row].Id));
                _rows[i] = button;
            }
        }

        private void BindRename(UIActionSet actions)
        {
            var caption = _layout.Find<TMP_Text>("Player");
            caption.rectTransform.anchoredPosition = new(495, -30);
            caption.text = "Player Name";
            _playerName = Instantiate(_roomName, _layout.Body);
            _playerName.name = "PlayerName";
            ((RectTransform)_playerName.transform).anchoredPosition = new(790, -25);
            _playerName.characterLimit = 32;
            _playerName.textComponent.fontSize = 19;
            ((TMP_Text)_playerName.placeholder).text = "Enter a name";
            _rename = Instantiate(_layout.Find<Button>("Logout"), _layout.Body);
            _rename.name = "Rename";
            ((RectTransform)_rename.transform).anchoredPosition = new(1210, -27);
            _rename.GetComponentInChildren<TMP_Text>().text = "Rename";
            actions.Bind("Rename", _rename, Rename);
            _playerName.onSubmit.AddListener(_ => Rename());
            _playerName.onValueChanged.AddListener(_ => UpdateRenameButton());
        }

        private void UpdateRenameButton()
        {
            string name = _playerName.text.Trim();
            _rename.interactable = !_waitingForWorld && name.Length > 0 && name != _savedName;
        }

        private void Rename()
        {
            if (_rename.interactable)
            {
                Send(_layout.Status, "Rename", _playerName.text);
            }
        }

        private static string DefaultRoomName(string name) => name.Substring(0, Mathf.Min(name.Length, 17)) + "'s Room";

        protected override void OnShow(object arg)
        {
            _waitingForWorld = true;
            _rooms = null;
            Player.RoomError = string.Empty;
            _playerName.SetTextWithoutNotify(Player.Name);
            Player.SpaceEnterFailed += OnEnterFailed;
            AuthModule.Instance.AvatarUpdated += OnAvatarUpdated;
            OnAvatarUpdated(null);
            UpdateRenameButton();
        }

        protected override void OnHide()
        {
            AuthModule.Instance.AvatarUpdated -= OnAvatarUpdated;
            if (Player != null)
            {
                Player.SpaceEnterFailed -= OnEnterFailed;
            }
        }

        private void OnEnterFailed(string error) => Player.RoomError = "Could not join. The room may be full or closed. Refresh the list.";

        private void OnAvatarUpdated(AuthAccountInfo account)
        {
            if (_waitingForWorld)
            {
                bool ready = Player.IsClientWorldInitialized;
                _layout.Find<Button>("Create").interactable = _layout.Find<Button>("Refresh").interactable = ready;
                if (ready)
                {
                    _waitingForWorld = false;
                    UpdateRenameButton();
                    Send(_layout.Status, "RequestRoomList");
                }
            }
            if (_savedName != Player.Name)
            {
                if (_savedName == null || _roomName.text == DefaultRoomName(_savedName))
                {
                    _roomName.text = DefaultRoomName(Player.Name);
                }
                _savedName = Player.Name;
                _playerName.SetTextWithoutNotify(_savedName);
                UpdateRenameButton();
            }
            _layout.Status.text = Player.RoomError;
            if (_rooms != Player.Rooms)
            {
                _rooms = Player.Rooms;
                ShowPage(0);
            }
        }

        private void ShowPage(int page)
        {
            _page = page;
            int pages = Mathf.Max(1, (_rooms.Length + PageSize - 1) / PageSize);
            _layout.Find<Button>("Prev").interactable = page > 0;
            _layout.Find<Button>("Next").interactable = page + 1 < pages;
            _layout.Find<TMP_Text>("Page").text = $"{page + 1} / {pages}";
            _layout.Find<TMP_Text>("Empty").gameObject.SetActive(_rooms.Length == 0);
            for (int i = 0; i < _rows.Length; i++)
            {
                int index = page * PageSize + i;
                var row = _rows[i];
                row.gameObject.SetActive(index < _rooms.Length);
                if (index >= _rooms.Length)
                {
                    continue;
                }
                var room = _rooms[index];
                row.interactable = room.Count < room.Capacity && room.BattleId == System.Guid.Empty;
                row.transform.Find("Name").GetComponent<TMP_Text>().text = room.Name;
                row.transform.Find("Owner").GetComponent<TMP_Text>().text = room.OwnerName;
                row.transform.Find("Count").GetComponent<TMP_Text>().text = $"{room.Count} / {room.Capacity}";
                row.transform.Find("Action").GetComponent<TMP_Text>().text =
                    room.BattleId != System.Guid.Empty ? "In Match" : row.interactable ? "Join" : "Full";
            }
        }
    }
}
