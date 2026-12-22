using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.Network;
using Assets.Scripts.DE.Client.UI;
using Moba.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Moba.Client.PanelLayout;
using static Moba.Client.RoomActions;

namespace Moba.Client
{
    // ApplicationRoot 在默认顺序的 LateUpdate 更新镜头，随后按最终画面投影头顶状态牌和小地图。
    [DefaultExecutionOrder(100)]
    [PanelMeta("Moba/Asb/UI/BattlePanel.prefab")]
    public sealed class BattlePanel : PanelBase
    {
        private PanelLayout _layout;
        private readonly RectTransform[] _billboards = new RectTransform[BattleSeat.Capacity];
        private readonly RectTransform[] _healthBars = new RectTransform[BattleSeat.Capacity];
        private BattleAttributePreview _attributes;
        private BattleGestures _gestures;
        private BattleMinimap _map;
        private RectTransform _mapRect;
        private RectTransform _performance;
        private Vector2 _performanceHome;
        private RectTransform _stick;
        private RectTransform _knob;
        private GameObject _menu;
        private TMP_Text _clock;
        private TMP_Text _latency;
        private NetworkTimeSync _sync;
        private int _seconds = -1;
        private int _ping = -2;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private BattleNetworkPanel _networkPanel;

        internal void SetNetworkPanel(bool visible)
        {
            if (visible && (_networkPanel == null || !_networkPanel.isActiveAndEnabled))
            {
                _networkPanel = NetworkGraphPanel.Open<BattleNetworkPanel>();
                _networkPanel.Init(Game.CurrentBattle, Game.GetGameSystem<NetworkTimeSync>(), _layout.Status.font);
            }
            else if (!visible && _networkPanel != null)
            {
                _networkPanel.Close();
                _networkPanel = null;
            }
        }
#endif

        protected override void Bind()
        {
            _layout = PanelLayout.Attach(gameObject, stretch: true);
            var topLeft = Vector2.up;
            var topRight = Vector2.one;
            var bottomRight = Vector2.right;
            var center = new Vector2(.5f, .5f);
            var navy = new Color32(10, 27, 45, 218);
            var gold = new Color32(255, 219, 152, 255);
            var surface = Create(_layout.Body, "Touch", center, Vector2.zero, Vector2.zero);
            surface.SetAsFirstSibling();
            surface.anchorMin = Vector2.zero;
            surface.anchorMax = Vector2.one;
            _gestures = surface.gameObject.AddComponent<BattleGestures>();
            _gestures.color = Color.clear;

            var billboards = Create(_layout.Body, "Billboards", center, Vector2.zero, Vector2.zero);
            billboards.SetAsFirstSibling();
            for (int slot = 0; slot < _billboards.Length; ++slot)
            {
                var plate = Create(billboards, $"Hero {slot + 1}", center, Vector2.zero, new(172, 26));
                plate.pivot = new(.5f, 0);
                Fill(plate, navy);
                var label = _layout.Label(plate, "", 18, Color.white);
                ConfigureName(label);
                label.rectTransform.anchoredPosition = new Vector2(0, 5);
                var track = Create(plate, "Health", new(.5f, 0), new(0, 7), new(90, 8));
                Fill(track, new Color32(3, 11, 20, 255));
                var bar = Create(track, "Current", Vector2.zero, Vector2.zero, Vector2.zero);
                bar.anchorMax = Vector2.one;
                Fill(bar, Color.white);
                _healthBars[slot] = bar;
                plate.gameObject.SetActive(false);
                _billboards[slot] = plate;
            }

            var frame = Create(_layout.Body, "Map frame", topLeft, Vector2.zero, new(244, 244));
            frame.pivot = topLeft;
            Fill(frame, navy);
            _mapRect = Create(frame, "Map", center, Vector2.zero, new(234, 234));
            _mapRect.gameObject.AddComponent<RectMask2D>();
            Place(_layout.Find<RectTransform>("Player"), topLeft, new(369, -38));
            _performance = (RectTransform)UIModule.Instance.DebugInfoLayerNode.transform.Find("PerformanceDataPanel");

            var info = Create(_layout.Body, "Match", topRight, new(-224, -53), new(222, 60));
            Fill(info, navy);
            _clock = _layout.Label(info, "", 27, Color.white, -51);
            _latency = _layout.Label(info, "", 21, new Color32(126, 237, 198, 255), 54);
            var menu = Create(_layout.Body, "Menu", topRight, new(-61, -53), new(84, 68));
            var background = Fill(menu, navy);
            background.raycastTarget = true;
            _layout.Label(menu, "MENU", 19, gold);
            var toggle = menu.gameObject.AddComponent<Button>();
            toggle.targetGraphic = background;
            toggle.onClick.AddListener(() => _menu.SetActive(!_menu.activeSelf));

            // 展开离房菜单时挡住战斗区域，保留原位置的 MENU 按钮供关闭。
            var overlay = Create(_layout.Body, "BattleMenu", center, Vector2.zero, Vector2.zero);
            overlay.anchorMin = Vector2.zero;
            overlay.anchorMax = Vector2.one;
            _menu = overlay.gameObject;
            _menu.SetActive(false);
            Fill(overlay, Color.clear).raycastTarget = true;
            _menu.AddComponent<UIActionSet>();
            var leave = _layout.Find<Button>("Leave");
            var leaveRect = (RectTransform)leave.transform;
            leaveRect.SetParent(overlay, false);
            Place(leaveRect, topRight, new(-104, -133));
            leaveRect.sizeDelta = new(168, 68);
            leave.onClick.AddListener(() => _layout.ShowResult(Player.LeaveRoom()));
            leave.gameObject.SetActive(true);

            _stick = Disc(_layout.Body, BattleControlGraphic.Kind.Stick, Vector2.zero, Vector2.zero, 218);
            _knob = Disc(_stick, BattleControlGraphic.Kind.Knob, center, Vector2.zero, 80);
            _layout.Label(Disc(_layout.Body, BattleControlGraphic.Kind.Attack, bottomRight, new(-152, 142), 174), "ATK", 32, gold);
            _layout.Label(Disc(_layout.Body, BattleControlGraphic.Kind.Skill, bottomRight, new(-356, 100), 114), "1", 34, Color.white);
            _layout.Label(Disc(_layout.Body, BattleControlGraphic.Kind.Skill, bottomRight, new(-287, 261), 114), "2", 34, Color.white);
            _layout.Label(Disc(_layout.Body, BattleControlGraphic.Kind.Skill, bottomRight, new(-123, 346), 114), "3", 34, Color.white);
            var portrait = _layout.Find<Image>("Player/Icon");
            portrait.raycastTarget = true;
            portrait.raycastPadding = new Vector4(-6, -6, -6, -6);
            _attributes = portrait.gameObject.AddComponent<BattleAttributePreview>();
            _attributes.Build(_layout);
            overlay.SetAsLastSibling();
            menu.SetAsLastSibling();
#if !UNITY_EDITOR
            _layout.Find<RectTransform>("Legend").gameObject.SetActive(false);
#endif
        }

        private static RectTransform Disc(Transform parent, BattleControlGraphic.Kind kind, Vector2 anchor,
            Vector2 offset, float diameter)
        {
            var rect = Create(parent, kind.ToString(), anchor, offset, Vector2.one * diameter);
            var disc = rect.gameObject.AddComponent<BattleControlGraphic>();
            disc.Control = kind;
            disc.raycastTarget = kind == BattleControlGraphic.Kind.Attack || kind == BattleControlGraphic.Kind.Skill;
            return rect;
        }

        protected override void OnShow(object arg)
        {
            _performanceHome = _performance.anchoredPosition;
            var battle = Game.CurrentBattle;
            _sync = Game.GetGameSystem<NetworkTimeSync>();
            var views = battle.Presentation.Heroes;
            _map = new BattleMinimap(_mapRect, battle.Battle.GetSystem<BattleNavigationSystem>().Map, views);
            _gestures.Bind(battle.Controls, _mapRect, _map, _stick, _knob);
            var names = (string[])arg;
            var heroes = battle.Battle.GetSystem<BattleInitDataSystem>().Heroes;
            for (int slot = 0; slot < _billboards.Length; ++slot)
            {
                var plate = _billboards[slot];
                var label = plate.GetComponentInChildren<TMP_Text>(true);
                label.text = names[slot];
                label.color = slot == views.LocalSlot ? new Color32(255, 219, 152, 255) : TeamColor(heroes[slot].Seat);
                float width = Mathf.Min(160, label.preferredWidth);
                label.rectTransform.sizeDelta = new(width, 26);
                plate.sizeDelta = new(Mathf.Max(98, width + 12), 36);
                _healthBars[slot].GetComponent<Image>().color = slot == views.LocalSlot
                    ? BattleAttributePreview.HealthColor : TeamColor(heroes[slot].Seat);
            }
            _billboards[views.LocalSlot].SetAsLastSibling();
            var seat = heroes[views.LocalSlot].Seat;
            _layout.Find<Image>("Player/Icon").sprite = views.HeroIcon(views.LocalSlot);
            _attributes.Bind(battle.Controls, views, Game.Heroes[seat.HeroId].Name);
            var playerName = _layout.Find<TMP_Text>("Player/Name");
            ConfigureName(playerName);
            playerName.text = names[views.LocalSlot];
            var team = _layout.Find<TMP_Text>("Player/Team");
            team.text = (seat.TeamId == 1 ? "Blue" : "Red") + "   /   Slot " + seat.SeatId;
            team.color = TeamColor(seat);
        }

        private static Color TeamColor(BattleSeat seat) => seat.TeamId == 1 ? new Color(.36f, .87f, 1) : new Color(1, .52f, .41f);

        private static void ConfigureName(TMP_Text label)
        {
            label.richText = false;
            label.parseCtrlCharacters = false;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
        }

        private void RefreshBillboards(Camera camera, BattleHeroPresentation views)
        {
            var viewport = camera.pixelRect;
            for (int slot = 0; slot < _billboards.Length; ++slot)
            {
                var plate = _billboards[slot];
                var screen = camera.WorldToScreenPoint(views.HeroPosition(slot) + Vector3.up * 2.6f);
                bool visible = screen.z > 0 && viewport.Contains(screen);
                if (plate.gameObject.activeSelf != visible)
                {
                    plate.gameObject.SetActive(visible);
                }
                if (visible)
                {
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(_layout.Body, screen, null, out var point);
                    plate.anchoredPosition = point;
                    var bar = _healthBars[slot];
                    float health = views.HealthRatio(slot);
                    if (bar.anchorMax.x != health)
                        bar.anchorMax = new Vector2(health, 1);
                }
            }
        }

        private void LateUpdate()
        {
            PositionPerformance();
            var battle = Game.CurrentBattle;
            if (battle == null || _map == null)
            {
                return;
            }
            var views = battle.Presentation.Heroes;
            _attributes.Refresh();
            if (battle.Presentation.Camera.CameraReady)
            {
                var camera = CameraModule.Instance.OutputCamera;
                RefreshBillboards(camera, views);
                _map.Refresh(camera, views);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                // 镜头已完成本帧 LateUpdate，记录与小地图视口相同的画面。
                if (battle.MovementTrace.Recording)
                {
                    battle.MovementTrace.Capture(battle, camera);
                }
#endif
            }
            int seconds = (int)(battle.FrameStateSync.LastAppliedServerFrameID / BattleInstance.FrameRate);
            if (_seconds != seconds)
            {
                _seconds = seconds;
                _clock.text = $"{seconds / 60:00}:{seconds % 60:00}";
            }
            int ping = _sync.Clock.IsSynchronized ? (int)(_sync.Clock.RoundTripTime / 1000) : -1;
            if (_ping != ping)
            {
                _ping = ping;
                _latency.text = ping < 0 ? "-- ms" : $"{ping} ms";
            }
        }

        private void PositionPerformance()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // 两种全屏网络图表都为性能读数预留了左上角。
            if (BattleNetworkPanel.AnyGraphVisible)
            {
                _performance.anchoredPosition = _performanceHome;
                return;
            }
#endif
            // 性能读数属于独立的调试层，按战斗画布的缩放对齐到英雄信息下方。
            _performance.position = _layout.Body.TransformPoint(_layout.Body.rect.xMin + 256, _layout.Body.rect.yMax - 88, 0);
        }

        protected override void OnHide()
        {
            _performance.anchoredPosition = _performanceHome;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            SetNetworkPanel(false);
#endif
            _attributes.Unbind();
            _gestures.Unbind();
            _menu.SetActive(false);
            _map?.Dispose();
            _map = null;
            _layout.Find<Image>("Player/Icon").sprite = null;
        }
    }
}
