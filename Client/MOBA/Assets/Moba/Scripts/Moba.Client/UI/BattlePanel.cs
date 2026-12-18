using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.Network;
using Assets.Scripts.DE.Client.UI;
using DE.Share.DataFramework;
using Moba.Battle;
using Moba.Share.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Moba.Client
{
    // ApplicationRoot 在默认顺序的 LateUpdate 更新镜头，随后按最终画面投影小地图。
    [DefaultExecutionOrder(100)]
    [PanelMeta("Moba/Asb/UI/BattlePanel.prefab")]
    public sealed class BattlePanel : MobaPanel
    {
        protected override bool StretchBody => true;
        private AssetLoadHandle _icon;
        private BattleGestures _gestures;
        private BattleMinimap _map;
        private RectTransform _mapRect;
        private RectTransform _performance;
        private Vector2 _performanceHome;
        private RectTransform _stick;
        private RectTransform _knob;
        private Button _leave;
        private TMP_Text _clock;
        private TMP_Text _latency;
        private NetworkTimeSync _sync;
        private int _seconds = -1;
        private int _ping = -2;
#if UNITY_EDITOR
        private TMP_Text _tips;
        private Vector2 _lastDirection;
        private const string GestureHint = "Drag stick to preview direction    /    Hold minimap to look";
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private BattleNetworkPanel _networkPanel;

        internal void SetNetworkPanel(bool visible)
        {
            if (visible && (_networkPanel == null || !_networkPanel.isActiveAndEnabled))
            {
                _networkPanel = NetworkGraphPanel.Open<BattleNetworkPanel>();
                _networkPanel.Init(Game.CurrentBattle, Game.GetGameSystem<NetworkTimeSync>(), Status.font);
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
            base.Bind();
            var topLeft = Vector2.up;
            var topRight = Vector2.one;
            var bottomRight = Vector2.right;
            var center = new Vector2(.5f, .5f);
            var navy = new Color32(10, 27, 45, 218);
            var gold = new Color32(255, 219, 152, 255);
            var surface = Create(Body, "Touch", center, Vector2.zero, Vector2.zero);
            surface.SetAsFirstSibling();
            surface.anchorMin = Vector2.zero;
            surface.anchorMax = Vector2.one;
            _gestures = surface.gameObject.AddComponent<BattleGestures>();
            _gestures.color = Color.clear;

            var frame = Create(Body, "Map frame", topLeft, Vector2.zero, new(244, 244));
            frame.pivot = topLeft;
            Fill(frame, navy);
            _mapRect = Create(frame, "Map", center, Vector2.zero, new(234, 234));
            _mapRect.gameObject.AddComponent<RectMask2D>();
            Place(Find<RectTransform>("Player"), topLeft, new(369, -38));
            _performance = (RectTransform)UIModule.Instance.DebugInfoLayerNode.transform.Find("PerformanceDataPanel");

            var info = Create(Body, "Match", topRight, new(-224, -53), new(222, 60));
            Fill(info, navy);
            _clock = Label(info, "", 27, Color.white, -51);
            _latency = Label(info, "", 21, new Color32(126, 237, 198, 255), 54);
            var menu = Create(Body, "Menu", topRight, new(-61, -53), new(84, 68));
            var background = Fill(menu, navy);
            background.raycastTarget = true;
            Label(menu, "MENU", 19, gold);
            var toggle = menu.gameObject.AddComponent<Button>();
            toggle.targetGraphic = background;
            toggle.onClick.AddListener(ToggleMenu);
            _leave = Find<Button>("Leave");
            Place((RectTransform)_leave.transform, topRight, new(-104, -133));
            ((RectTransform)_leave.transform).sizeDelta = new(168, 68);
            _leave.onClick.AddListener(() => Send("LeaveRoom", Game.CurrentSpaceEntity.Guid));
            _leave.gameObject.SetActive(false);

            _stick = Disc(Body, BattleControlGraphic.Kind.Stick, Vector2.zero, Vector2.zero, 218);
            _knob = Disc(_stick, BattleControlGraphic.Kind.Knob, center, Vector2.zero, 80);
            Label(Disc(Body, BattleControlGraphic.Kind.Attack, bottomRight, new(-152, 142), 174), "ATK", 32, gold);
            Label(Disc(Body, BattleControlGraphic.Kind.Skill, bottomRight, new(-356, 100), 114), "1", 34, Color.white);
            Label(Disc(Body, BattleControlGraphic.Kind.Skill, bottomRight, new(-287, 261), 114), "2", 34, Color.white);
            Label(Disc(Body, BattleControlGraphic.Kind.Skill, bottomRight, new(-123, 346), 114), "3", 34, Color.white);
#if UNITY_EDITOR
            _tips = Find<TMP_Text>("Legend/Tips");
            _tips.text = GestureHint;
#else
            Find<RectTransform>("Legend").gameObject.SetActive(false);
#endif
        }

        private static RectTransform Create(Transform parent, string name, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = size;
            Place(rect, anchor, offset);
            return rect;
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 offset)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = offset;
        }

        private static Image Fill(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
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

        private TMP_Text Label(RectTransform parent, string text, float size, Color color, float offset = 0)
        {
            var area = parent.rect.size;
            if (offset != 0) area.x *= .5f;
            var rect = Create(parent, "Label", new(.5f, .5f), new(offset, 0), area);
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = Status.font;
            label.fontSize = size;
            label.alignment = TextAlignmentOptions.Center;
            label.color = color;
            label.raycastTarget = false;
            label.text = text;
            return label;
        }

        private void ToggleMenu()
        {
            bool open = !_leave.gameObject.activeSelf;
            _gestures.enabled = !open;
            Game.CurrentBattle.Presentation.Scene.TouchActive = open;
            _leave.gameObject.SetActive(open);
        }

        protected override void OnShow(object arg)
        {
            base.OnShow(arg);
            _performanceHome = _performance.anchoredPosition;
            var battle = Game.CurrentBattle;
            _sync = Game.GetGameSystem<NetworkTimeSync>();
            _map = new BattleMinimap(_mapRect, battle.Battle.GetSystem<BattleNavigationSystem>().Map);
            _gestures.enabled = true;
            _gestures.Bind(battle, _mapRect, _map, _stick, _knob);
            var seat = (BattleSeat)arg;
            var row = DataRuntime.GetTable<HeroDataTable>().GetRow(DataTableKey.FromInt32(seat.HeroId));
            _icon = AssetModule.Instance.LoadAssetAsync<Sprite>(row.IconPath);
            Find<Image>("Player/Icon").sprite = _icon.WaitForCompletion<Sprite>();
            Find<TMP_Text>("Player/Name").text = row.Name;
            var team = Find<TMP_Text>("Player/Team");
            team.text = (seat.TeamId == 1 ? "Blue" : "Red") + "   /   Slot " + seat.SeatId;
            team.color = seat.TeamId == 1 ? new Color(.36f, .87f, 1) : new Color(1, .52f, .41f);
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            PositionPerformance();
            var battle = Game.CurrentBattle;
            if (battle == null || _map == null)
            {
                return;
            }
            var scene = battle.Presentation.Scene;
            if (scene.CameraReady)
            {
                _map.Refresh(CameraModule.Instance.OutputCamera, scene.LocalPosition);
            }
#if UNITY_EDITOR
            var direction = battle.Input.StickDirection;
            if (_lastDirection != direction)
            {
                _lastDirection = direction;
                if (direction == Vector2.zero)
                {
                    _tips.text = GestureHint;
                }
                else
                {
                    _tips.SetText("Stick preview    X {0:2}    Y {1:2}", direction.x, direction.y);
                }
            }
#endif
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
            _performance.position = Body.TransformPoint(Body.rect.xMin + 256, Body.rect.yMax - 88, 0);
        }

        protected override void OnHide()
        {
            _performance.anchoredPosition = _performanceHome;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            SetNetworkPanel(false);
#endif
            _gestures.Unbind();
            _leave.gameObject.SetActive(false);
            _map?.Dispose();
            _map = null;
            Find<Image>("Player/Icon").sprite = null;
            _icon?.Release();
            _icon = null;
            base.OnHide();
        }
    }
}
