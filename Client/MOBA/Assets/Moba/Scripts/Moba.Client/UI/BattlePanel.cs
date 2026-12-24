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
        private readonly RectTransform[] _shieldBars = new RectTransform[BattleSeat.Capacity];
        private readonly TMP_Text[] _respawnLabels = new TMP_Text[BattleSeat.Capacity];
        private BattleFloatingText _floatingText;
        private BattleGestures _gestures;
        private BattleMinimap _map;
        private RectTransform _mapRect;
        private RectTransform _performance;
        private Vector2 _performanceHome;
        private RectTransform _stick;
        private RectTransform _knob;
        private readonly BattleAbilityButton[] _buttons = new BattleAbilityButton[4];
        private BattleInputController _controls;
        private BattleReplayBar _replayBar;
        private Image _cancelAbility;
        private RectTransform _aim;
        private RectTransform _aimKnob;
        private TMP_Text _hint;
        private readonly TMP_Text[] _targetMarks = new TMP_Text[2];
        private readonly TMP_Text[] _buttonHints = new TMP_Text[4];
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
                var shield = Create(track, "Shield", Vector2.zero, Vector2.zero, Vector2.zero);
                Fill(shield, new Color32(175, 229, 255, 255));
                _shieldBars[slot] = shield;
                var timer = _layout.Label(plate, "", 17, gold);
                timer.rectTransform.anchoredPosition = new Vector2(0, -17);
                _respawnLabels[slot] = timer;
                plate.gameObject.SetActive(false);
                _billboards[slot] = plate;
            }

            _floatingText = new BattleFloatingText(_layout, _billboards);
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
            var portrait = _layout.Find<Image>("Player/Icon");
            portrait.raycastTarget = true;
            portrait.raycastPadding = new Vector4(-6, -6, -6, -6);
            _attributes = portrait.gameObject.AddComponent<BattleAttributePreview>();
            _attributes.Build(_layout);
            var menu = Create(_layout.Body, "Menu", topRight, new(-61, -53), new(84, 68));
            if (Game.CurrentBattle.IsReplay)
            {
                gameObject.AddComponent<UIActionSet>();
                _layout.Find<Button>("Leave").gameObject.SetActive(false);
                _layout.Find<RectTransform>("Legend").gameObject.SetActive(false);
                _layout.ButtonLabel(menu, "EXIT", navy, gold).onClick.AddListener(Game.EndBattle);
                _latency.text = "REPLAY";
                _replayBar = new BattleReplayBar(_layout, Game.CurrentBattle.Replay, Observe);
                return;
            }
            var surface = Create(_layout.Body, "Touch", center, Vector2.zero, Vector2.zero);
            surface.SetSiblingIndex(1);
            surface.anchorMin = Vector2.zero;
            surface.anchorMax = Vector2.one;
            _gestures = surface.gameObject.AddComponent<BattleGestures>();
            _gestures.color = Color.clear;
            var toggle = _layout.ButtonLabel(menu, "MENU", navy, gold);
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
            var cancel = Create(_layout.Body, "Cancel ability", bottomRight, new(-141, 531), new(170, 78));
            _cancelAbility = Fill(cancel, navy);
            _cancelAbility.raycastTarget = true;
            _layout.Label(cancel, "CANCEL", 23, Color.white);
            var cancelButton = cancel.gameObject.AddComponent<Button>();
            cancelButton.targetGraphic = _cancelAbility;
            cancelButton.onClick.AddListener(() =>
            {
                if (_controls?.Abilities?.State.Selecting == true) _controls.Abilities.Cancel();
            });
            cancel.gameObject.SetActive(false);

            void AddButton(AbilitySlot slot, Vector2 position)
            {
                bool attack = slot == AbilitySlot.BasicAttack;
                var kind = attack ? BattleControlGraphic.Kind.Attack : BattleControlGraphic.Kind.Skill;
                var disc = Disc(_layout.Body, kind, bottomRight, position, attack ? 174 : 114);
                var label = _layout.Label(disc, attack ? "ATK" : ((int)slot).ToString(), attack ? 32 : 34, attack ? gold : Color.white);
                if (!attack)
                {
                    label.rectTransform.anchoredPosition = Vector2.up * 11;
                    var mode = _layout.Label(disc, "", 16, new Color32(171, 224, 249, 255));
                    mode.rectTransform.anchoredPosition = Vector2.down * 21;
                    _buttonHints[(int)slot] = mode;
                }
                var button = disc.gameObject.AddComponent<BattleAbilityButton>();
                button.Init(slot, cancel);
                _buttons[(int)slot] = button;
            }
            AddButton(AbilitySlot.BasicAttack, new(-152, 142));
            AddButton(AbilitySlot.Skill1, new(-356, 100));
            AddButton(AbilitySlot.Skill2, new(-287, 261));
            AddButton(AbilitySlot.Skill3, new(-123, 346));
            _aim = Disc(_layout.Body, BattleControlGraphic.Kind.Stick, center, Vector2.zero, 2 * BattleAbilityInputController.Radius);
            _aimKnob = Disc(_aim, BattleControlGraphic.Kind.Knob, center, Vector2.zero, 44);
            _aim.gameObject.SetActive(false);
            var hint = Create(_layout.Body, "Ability hint", new(.5f, 1), new(0, -62), new(410, 54));
            Fill(hint, navy);
            _hint = _layout.Label(hint, "", 22, Color.white);
            hint.gameObject.SetActive(false);
            for (int i = 0; i < _targetMarks.Length; ++i)
            {
                var mark = Create(_layout.Body, "Ability target", center, Vector2.zero, new(144, 30));
                Fill(mark, navy);
                _targetMarks[i] = _layout.Label(mark, "", 18, gold);
                mark.gameObject.SetActive(false);
            }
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
            var views = battle.Presentation.Heroes;
            _map = new BattleMinimap(_mapRect, battle.Battle.GetSystem<BattleNavigationSystem>().Map, views);
            if (!battle.IsReplay)
            {
                _sync = Game.GetGameSystem<NetworkTimeSync>();
                _controls = battle.Controls;
                _controls.BindAbilities(Game.Config, _billboards);
                foreach (var button in _buttons) button.Input = _controls.Abilities;
                for (int i = 1; i < _buttons.Length; ++i) _buttonHints[i].text = _controls.Abilities.ButtonHint((AbilitySlot)i);
                _gestures.Bind(_controls, _mapRect, _map, _stick, _knob);
            }
            ShowHeroes(battle, (string[])arg);
        }

        private void Observe(int direction)
        {
            var battle = Game.CurrentBattle;
            var views = battle.Presentation.Heroes;
            _attributes.Unbind();
            views.Observe((views.LocalSlot + direction + BattleSeat.Capacity) % BattleSeat.Capacity);
            ShowHeroes(battle, null);
        }

        private void ShowHeroes(ClientBattle battle, string[] names)
        {
            var views = battle.Presentation.Heroes;
            _map.Highlight(views.LocalSlot);
            var heroes = battle.Battle.GetSystem<BattleInitDataSystem>().Heroes;
            for (int slot = 0; slot < _billboards.Length; ++slot)
            {
                var plate = _billboards[slot];
                var label = plate.GetComponentInChildren<TMP_Text>(true);
                label.text = battle.IsReplay ? Game.Heroes[heroes[slot].Seat.HeroId].Name : names[slot];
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
            playerName.text = battle.IsReplay ? Game.Heroes[seat.HeroId].Name : names[views.LocalSlot];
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
                    int seconds = views.RespawnSeconds(slot);
                    var label = _respawnLabels[slot];
                    label.gameObject.SetActive(seconds > 0);
                    bar.parent.gameObject.SetActive(seconds == 0);
                    if (seconds > 0)
                    {
                        label.SetText("Respawn {0}s", seconds);
                        continue;
                    }
                    float health = views.HealthRatio(slot);
                    var shield = _shieldBars[slot];
                    shield.anchorMin = new Vector2(health, 0);
                    shield.anchorMax = new Vector2(health + views.ShieldRatio(slot), 1);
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
                _floatingText.Refresh(battle.Presentation.Events);
                RefreshAbilities(battle);
                _map.Refresh(camera, views);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                // 镜头已完成本帧 LateUpdate，记录与小地图视口相同的画面。
                if (battle.MovementTrace.Recording)
                {
                    battle.MovementTrace.Capture(battle, camera);
                }
#endif
            }
            ulong frame = battle.IsReplay ? battle.CurrentFrameID : battle.FrameStateSync.LastAppliedServerFrameID;
            int seconds = (int)(frame / BattleInstance.FrameRate);
            if (_seconds != seconds)
            {
                _seconds = seconds;
                _clock.text = $"{seconds / 60:00}:{seconds % 60:00}";
            }
            if (battle.IsReplay)
            {
                _replayBar.Refresh();
                return;
            }
            int ping = _sync.Clock.IsSynchronized ? (int)(_sync.Clock.RoundTripTime / 1000) : -1;
            if (_ping != ping)
            {
                _ping = ping;
                _latency.text = ping < 0 ? "-- ms" : $"{ping} ms";
            }
        }

        private void RefreshAbilities(ClientBattle battle)
        {
            var input = _controls?.Abilities;
            if (input == null) return;
            var state = input.State;
            foreach (var button in _buttons) button.Highlight(state);
            _cancelAbility.gameObject.SetActive(state.Phase != BattleAbilityInputPhase.Idle);
            _cancelAbility.color = state.IsCancelling ? new Color32(205, 56, 67, 250) : new Color32(110, 44, 62, 230);
            _aim.gameObject.SetActive(state.Aiming);
            if (state.Aiming)
            {
                _aim.anchoredPosition = state.PressPosition;
                _aimKnob.anchoredPosition = state.Offset;
            }
            var hint = input.Hint;
            _hint.transform.parent.gameObject.SetActive(hint != null);
            _hint.text = hint ?? "";
            var targets = battle.Presentation.Targets;
            var selection = targets.Labels;
            bool pair = selection.Kind == BattleTargetKind.EntityPair;
            MarkTarget(battle, _targetMarks[0], selection.EntityId, pair ? "1 / 2" : targets.Caption, targets.Remaining);
            MarkTarget(battle, _targetMarks[1], selection.SecondEntityId, "2 / 2", 0);
        }

        private void MarkTarget(ClientBattle battle, TMP_Text label, BattleEntityId id, string text, float remaining)
        {
            var mark = (RectTransform)label.transform.parent;
            if (id.IsValid && battle.Battle.GetSystem<BattleEntitySystem>().TryGetEntity(id, out var entity))
            {
                var plate = _billboards[((BattleHero)entity).Seat.SeatId - 1];
                label.SetText(text, remaining);
                mark.anchoredPosition = plate.anchoredPosition + Vector2.up * 44;
                mark.gameObject.SetActive(plate.gameObject.activeSelf);
            }
            else mark.gameObject.SetActive(false);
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
            _floatingText.HideUnused();
            _map?.Dispose();
            _map = null;
            _layout.Find<Image>("Player/Icon").sprite = null;
            if (_replayBar != null) return;
            _gestures.Unbind();
            _controls.UnbindAbilities();
            _controls = null;
            foreach (var button in _buttons)
            {
                button.Input = null;
                button.Highlight(default);
            }
            _cancelAbility.gameObject.SetActive(false);
            _aim.gameObject.SetActive(false);
            _hint.transform.parent.gameObject.SetActive(false);
            foreach (var mark in _targetMarks) mark.transform.parent.gameObject.SetActive(false);
            _menu.SetActive(false);
        }
    }
}
