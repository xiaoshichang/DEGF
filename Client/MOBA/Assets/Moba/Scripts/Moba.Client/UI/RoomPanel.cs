using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using DE.Share.DataFramework;
using Moba.Battle;
using Moba.Share.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Moba.Client.RoomActions;

namespace Moba.Client
{
    [PanelMeta("Moba/Asb/UI/RoomPanel.prefab")]
    public sealed class RoomPanel : PanelBase
    {
        private PanelLayout _layout;
        private readonly Button[] _seats = new Button[BattleSeat.Capacity];
        private readonly Dictionary<int, Button> _heroes = new Dictionary<int, Button>();
        private readonly List<AssetLoadHandle> _icons = new List<AssetLoadHandle>();
        private ClientMOBASpace _room;
        private Button _ready;
        private Button _start;
        private TMP_InputField _message;
        private TMP_Text _chat;
        private ScrollRect _scroll;

        protected override void Bind()
        {
            _layout = PanelLayout.Attach(gameObject);
            var actions = gameObject.AddComponent<UIActionSet>();
            _layout.Find<Button>("Logout").onClick.AddListener(() => AuthModule.Instance.Logout());
            _room = (ClientMOBASpace)Game.CurrentSpaceEntity;
            _layout.Find<TMP_Text>("Title").text = _room.RoomName;
            _layout.Find<Button>("Leave").onClick.AddListener(() => _layout.ShowResult(Player.LeaveRoom()));
            _ready = _layout.Find<Button>("Ready");
            actions.Bind(Game.Input.ToggleReady, _ready, () => _layout.ShowResult(Player.ToggleReady()));
            _start = _layout.Find<Button>("Start");
            _start.onClick.AddListener(() => _layout.ShowResult(Player.RequestStartBattle()));
            _message = _layout.Find<TMP_InputField>("Message");
            _message.onSubmit.AddListener(_ => SendChat());
            _layout.Find<Button>("Send").onClick.AddListener(SendChat);
            _scroll = _layout.Find<ScrollRect>("Chat");
            _chat = _scroll.content.GetComponent<TMP_Text>();
            BindSeats();
            BindHeroes();
        }

        private void BindSeats()
        {
            var first = _layout.Find<Button>("Seat");
            for (int i = 0; i < _seats.Length; i++)
            {
                int seatId = i + 1;
                var seat = i == 0 ? first : Instantiate(first, _layout.Body);
                var offset = new Vector2(i / BattleSeat.TeamSize * 792, -(i % BattleSeat.TeamSize) * 72);
                ((RectTransform)seat.transform).anchoredPosition = ((RectTransform)first.transform).anchoredPosition + offset;
                seat.transform.Find("Number").GetComponent<TMP_Text>().text = (i % BattleSeat.TeamSize + 1).ToString("00");
                seat.onClick.AddListener(() => _layout.ShowResult(Player.ChooseSeat(seatId)));
                _seats[i] = seat;
            }
        }

        private void BindHeroes()
        {
            const int columns = 5;
            var first = _layout.Find<Button>("Hero");
            var template = (RectTransform)first.transform;
            var step = template.sizeDelta + new Vector2(7, 6);
            foreach (var row in DataRuntime.GetTable<HeroDataTable>().GetRows().OrderBy(row => row.Id.AsInt32()))
            {
                int id = row.Id.AsInt32();
                var button = _heroes.Count == 0 ? first : Instantiate(first, _layout.Body);
                var offset = new Vector2(_heroes.Count % columns * step.x, -(_heroes.Count / columns) * step.y);
                ((RectTransform)button.transform).anchoredPosition = template.anchoredPosition + offset;
                button.transform.Find("Label").GetComponent<TMP_Text>().text = row.Name;
                button.onClick.AddListener(() => _layout.ShowResult(Player.SelectHero(id)));
                _heroes.Add(id, button);
            }
        }

        private void LoadIcons()
        {
            foreach (var row in DataRuntime.GetTable<HeroDataTable>().GetRows())
            {
                var button = _heroes[row.Id.AsInt32()];
                var handle = AssetModule.Instance.LoadAssetAsync<Sprite>(row.IconPath);
                _icons.Add(handle);
                button.transform.Find("Icon").GetComponent<Image>().sprite = handle.WaitForCompletion<Sprite>();
            }
        }

        protected override void OnShow(object arg)
        {
            // 离房弹出战斗面板时，旧房间面板会在出栈前短暂恢复。
            if (Game.RoomPlayer == null || Game.CurrentSpaceEntity != _room)
            {
                return;
            }
            LoadIcons();
            Player.RoomError = string.Empty;
            _room.ChatChanged += RefreshChat;
            AuthModule.Instance.AvatarUpdated += Refresh;
            RefreshChat();
            Refresh(null);
        }

        protected override void OnHide()
        {
            AuthModule.Instance.AvatarUpdated -= Refresh;
            _room.ChatChanged -= RefreshChat;
            foreach (var handle in _icons)
            {
                handle.Release();
            }
            _icons.Clear();
        }

        private void SendChat()
        {
            if (!string.IsNullOrWhiteSpace(_message.text) && _layout.ShowResult(Player.SendRoomChat(_message.text)))
            {
                _message.text = string.Empty;
            }
        }

        private void RefreshChat()
        {
            _chat.text = string.Join("\n", _room.Chat);
            _scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _chat.preferredHeight);
            _scroll.verticalNormalizedPosition = 0;
        }

        private void Refresh(AuthAccountInfo account)
        {
            _layout.Status.text = Player.RoomError;
            var members = _room.Entities.Values.OfType<IRoomMember>().ToArray();
            for (int i = 0; i < _seats.Length; ++i)
            {
                DrawSeat(_seats[i], members.FirstOrDefault(p => p.SeatId == i + 1));
            }
            foreach (var hero in _heroes)
            {
                hero.Value.transform.Find("Selected").gameObject.SetActive(Player.HeroId == hero.Key);
            }
            _ready.interactable = Player.HeroId != 0;
            _ready.GetComponentInChildren<TMP_Text>().text = Player.Ready ? "Unready" : "Ready";
            _start.gameObject.SetActive(Player.Guid == _room.OwnerId);
            _start.interactable = members.All(p => p.Ready);
            int ai = BattleSeat.Capacity - members.Length;
            _layout.Find<TMP_Text>("Summary").text = $"Players: {members.Length}   /   AI: {ai}";
        }

        private void DrawSeat(Button seat, IRoomMember member)
        {
            seat.interactable = member == null;
            int heroId = member?.HeroId ?? 0;
            string name = member?.Name ?? "Open";
            if (member?.Guid == _room.OwnerId)
            {
                name += "  [Host]";
            }
            if (member?.Guid == Player.Guid)
            {
                name = "[You]  " + name;
            }
            seat.transform.Find("Name").GetComponent<TMP_Text>().text = name;
            seat.transform.Find("Role").GetComponent<TMP_Text>().text = heroId == 0
                ? string.Empty : DataRuntime.GetTable<HeroDataTable>().GetRow(DataTableKey.FromInt32(heroId)).Name;
            var icon = seat.transform.Find("Icon").GetComponent<Image>();
            icon.enabled = heroId != 0;
            icon.sprite = heroId == 0 ? null : _heroes[heroId].transform.Find("Icon").GetComponent<Image>().sprite;
            seat.transform.Find("State").GetComponent<TMP_Text>().text = member == null ? "Take Slot" : member.Ready ? "Ready" : "Not Ready";
        }
    }
}
