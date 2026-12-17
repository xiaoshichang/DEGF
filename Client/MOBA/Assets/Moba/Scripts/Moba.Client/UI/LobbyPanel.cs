using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Moba.Client
{
    [PanelMeta("Moba/Asb/UI/LobbyPanel.prefab")]
    public sealed class LobbyPanel : MobaPanel
    {
        private const int PageSize = 7;
        private readonly Button[] _rows = new Button[PageSize];
        private RoomSummary[] _rooms;
        private TMP_InputField _name;
        private int _page;
        private bool _waitingForWorld;

        protected override void Bind()
        {
            base.Bind();
            BindLogout();
            _name = Find<TMP_InputField>("RoomName");
            _name.text = Player.PlayerName + "'s Room";
            Find<Button>("Create").onClick.AddListener(() => Send("CreateRoom", _name.text));
            Find<Button>("Refresh").onClick.AddListener(() => Send("RequestRoomList"));
            Find<Button>("Prev").onClick.AddListener(() => ShowPage(_page - 1));
            Find<Button>("Next").onClick.AddListener(() => ShowPage(_page + 1));
            var first = Find<Button>("RoomRow");
            for (int i = 0; i < _rows.Length; ++i)
            {
                int row = i;
                var button = i == 0 ? first : Instantiate(first, Body);
                ((RectTransform)button.transform).anchoredPosition = ((RectTransform)first.transform).anchoredPosition + Vector2.down * (i * 78);
                button.onClick.AddListener(() => Send("JoinRoom", _rooms[_page * PageSize + row].Id));
                _rows[i] = button;
            }
        }

        protected override void OnShow(object arg)
        {
            base.OnShow(arg);
            _waitingForWorld = true;
            _rooms = null;
            Player.RoomError = string.Empty;
            Find<TMP_Text>("Player").text = Player.PlayerName;
            Player.SpaceEnterFailed += OnEnterFailed;
            AuthModule.Instance.AvatarUpdated += OnAvatarUpdated;
            OnAvatarUpdated(null);
        }

        protected override void OnHide()
        {
            AuthModule.Instance.AvatarUpdated -= OnAvatarUpdated;
            if (Player != null)
            {
                Player.SpaceEnterFailed -= OnEnterFailed;
            }
            base.OnHide();
        }

        private void OnEnterFailed(string error) => Player.RoomError = "Could not join. The room may be full or closed. Refresh the list.";

        private void OnAvatarUpdated(AuthAccountInfo account)
        {
            if (_waitingForWorld)
            {
                bool ready = Player.IsClientWorldInitialized;
                Find<Button>("Create").interactable = Find<Button>("Refresh").interactable = ready;
                if (ready)
                {
                    _waitingForWorld = false;
                    Send("RequestRoomList");
                }
            }
            Status.text = Player.RoomError;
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
            Find<Button>("Prev").interactable = page > 0;
            Find<Button>("Next").interactable = page + 1 < pages;
            Find<TMP_Text>("Page").text = $"{page + 1} / {pages}";
            Find<TMP_Text>("Empty").gameObject.SetActive(_rooms.Length == 0);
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
