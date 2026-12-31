using System.Collections.Generic;
using Moba.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Moba.Client.PanelLayout;
using static Moba.Client.RoomActions;

namespace Moba.Client
{
    /// <summary>按席位管理英雄头顶状态牌。选敌和目标标记复用同一组投影节点。</summary>
    internal sealed class BattleHeroBillboards
    {
        internal readonly RectTransform[] Plates = new RectTransform[BattleSeat.Capacity];
        private readonly List<(RectTransform plate, BattleHealthBar bar, StatusRow statuses)> _summons = new();
        private readonly PanelLayout _layout;
        private const float BarWidth = 90;
        private readonly StatusRow[] _statuses = new StatusRow[BattleSeat.Capacity];
        private readonly TMP_Text[] _names = new TMP_Text[BattleSeat.Capacity];
        private readonly BattleHealthBar[] _healthBars = new BattleHealthBar[BattleSeat.Capacity];
        private readonly RectTransform[] _manaBars = new RectTransform[BattleSeat.Capacity];
        private readonly RectTransform[] _channelBars = new RectTransform[BattleSeat.Capacity];
        private readonly TMP_Text[] _respawnLabels = new TMP_Text[BattleSeat.Capacity];
        private readonly BattleFloatingText _floatingText;
        private readonly RectTransform _body;
        private readonly Color32 _gold;

        internal BattleHeroBillboards(PanelLayout layout, Color32 navy, Color32 gold)
        {
            _layout = layout;
            _body = layout.Body;
            _gold = gold;
            var center = new Vector2(.5f, .5f);
            var billboards = Create(_body, "Billboards", center, Vector2.zero, Vector2.zero);
            billboards.SetAsFirstSibling();
            for (int slot = 0; slot < Plates.Length; ++slot)
            {
                var plate = Create(billboards, $"Hero {slot + 1}", center, Vector2.zero, new(172, 40));
                plate.pivot = new(.5f, 0);
                Fill(plate, navy);
                _statuses[slot] = new StatusRow(layout, plate);
                var label = layout.Label(plate, "", 18, Color.white);
                ConfigureName(label);
                _names[slot] = label;
                label.rectTransform.anchoredPosition = new Vector2(0, 8);
                _healthBars[slot] = new BattleHealthBar(ResourceBar(plate, "Health", 12, 8, Color.white));
                _manaBars[slot] = ResourceBar(plate, "Mana", 5, 4, BattleAttributePreview.ManaColor);
                _channelBars[slot] = ResourceBar(plate, "Channel", -4, 5, gold);
                var timer = layout.Label(plate, "", 17, gold);
                timer.rectTransform.anchoredPosition = new Vector2(0, -11);
                _respawnLabels[slot] = timer;
                plate.gameObject.SetActive(false);
                Plates[slot] = plate;
            }

            _floatingText = new BattleFloatingText(layout, billboards);
        }

        private static RectTransform ResourceBar(RectTransform plate, string name, float y, float height, Color color)
        {
            var track = Create(plate, name, new(.5f, 0), new(0, y), new(BarWidth, height));
            Fill(track, new Color32(3, 11, 20, 255));
            var bar = Create(track, "Current", Vector2.zero, Vector2.zero, Vector2.zero);
            Fill(bar, color);
            return bar;
        }

        internal void Show(IReadOnlyList<HeroInitData> heroes, int localSlot, bool isReplay, string[] names)
        {
            for (int slot = 0; slot < Plates.Length; ++slot)
            {
                var plate = Plates[slot];
                var label = _names[slot];
                label.text = isReplay ? Game.Heroes[heroes[slot].Seat.HeroId].Name : names[slot];
                label.color = slot == localSlot ? _gold : TeamColor(heroes[slot].Seat);
                float width = Mathf.Min(160, label.preferredWidth);
                label.rectTransform.sizeDelta = new(width, 26);
                plate.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Max(98, width + 12));
                _healthBars[slot].Health.color = slot == localSlot
                    ? BattleAttributePreview.HealthColor : TeamColor(heroes[slot].Seat);
            }
            Plates[localSlot].SetAsLastSibling();
        }

        internal static Color TeamColor(BattleSeat seat) => seat.TeamId == 1 ? new Color(.36f, .87f, 1) : new Color(1, .52f, .41f);

        internal static void ConfigureName(TMP_Text label)
        {
            label.richText = false;
            label.parseCtrlCharacters = false;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
        }

        // 锁定、追击、选敌提示跟在图标行上方，保留原有的血条点选区域。
        internal float Height(int slot) => Plates[slot].rect.height + _statuses[slot].Height;

        private sealed class StatusRow
        {
            private const float Size = 28, Gap = 3;
            private readonly RectTransform _row;
            private readonly List<Image> _controls = new();
            private readonly TMP_Text _venom, _bleed, _fist;
            private readonly RectTransform _mark;
            internal float Height => _row.gameObject.activeSelf ? Size + Gap : 0;

            internal StatusRow(PanelLayout layout, RectTransform plate)
            {
                var center = new Vector2(.5f, .5f);
                _row = Create(plate, "Statuses", new(.5f, 1), new(0, Gap + Size / 2), new(BarWidth, Size));
                var venom = Create(_row, "Venom", center, Vector2.zero, new(Size, Size));
                var bottle = Create(venom, "Bottle", center, new(0, -3), new(26, 20));
                var lime = new Color32(222, 240, 134, 255);
                Fill(bottle, new Color32(34, 65, 48, 248));
                Fill(Create(bottle, "Rim", center, new(0, 15), new(12, 4)), lime);
                Fill(Create(bottle, "Neck", center, new(0, 11), new(8, 5)), new Color32(71, 132, 80, 255));
                Fill(Create(bottle, "Base", center, new(0, -9), new(24, 2)), lime);
                _venom = layout.Label(venom, "", 18, lime);
                _venom.rectTransform.anchoredPosition = new(0, -2);

                var bleed = Create(_row, "Bleed", center, Vector2.zero, new(Size, Size));
                var drop = Create(bleed, "Drop", center, new(0, -3), new(26, 20));
                Fill(drop, new Color32(85, 28, 37, 248));
                var tip = Create(drop, "Tip", center, new(0, 10), new(10, 10));
                Fill(tip, new Color32(199, 73, 54, 255));
                tip.localRotation = Quaternion.Euler(0, 0, 45);
                _bleed = layout.Label(bleed, "", 18, new Color32(255, 209, 164, 255));
                _bleed.rectTransform.anchoredPosition = new(0, -2);

                var fist = Create(_row, "FistMark", center, Vector2.zero, new(Size, Size));
                var gold = new Color32(255, 211, 113, 255);
                Fill(Create(fist, "Palm", center, new(0, -2), new(24, 21)), new Color32(92, 53, 23, 248));
                for (int i = 0; i < 4; ++i)
                    Fill(Create(fist, "Knuckle", center, new(i * 6 - 9, 10), new(5, 6)), gold);
                _fist = layout.Label(fist, "", 18, gold);
                _fist.rectTransform.anchoredPosition = new(0, -2);

                _mark = Create(_row, "BladeMark", center, Vector2.zero, new(Size, Size));
                var seal = Create(_mark, "Seal", center, Vector2.zero, new(19, 19));
                seal.localRotation = Quaternion.Euler(0, 0, 45);
                Fill(seal, new Color32(32, 72, 76, 248));
                Fill(Create(seal, "Edge", center, new(0, 0), new(4, 19)), new Color32(128, 213, 189, 255));
                Fill(Create(seal, "Glint", center, new(0, 1), new(14, 3)), new Color32(255, 225, 131, 255));
                _row.gameObject.SetActive(false);
            }

            internal void Refresh(BattlePresentationUnitView hero)
            {
                var icons = hero.StatusIcons;
                _row.gameObject.SetActive(icons.Count > 0);
                if (icons.Count == 0)
                {
                    return;
                }
                // 从血条左端排起，超出血条宽度时整行居中展开。
                float x = (Size - Mathf.Max(BarWidth, icons.Count * (Size + Gap) - Gap)) / 2;
                int used = 0;
                bool venom = false, bleed = false, fist = false, mark = false;
                foreach (var (kind, icon, stacks) in icons)
                {
                    RectTransform rect;
                    if (icon != null)
                    {
                        if (used == _controls.Count)
                        {
                            var bubble = Create(_row, "Control", new(.5f, .5f), Vector2.zero, new(Size, Size));
                            var image = Fill(bubble, Color.white);
                            image.preserveAspect = true;
                            _controls.Add(image);
                        }
                        var control = _controls[used++];
                        control.sprite = icon;
                        control.enabled = true;
                        rect = control.rectTransform;
                    }
                    else if (kind == BattlePresentationCues.BladeMark)
                    {
                        mark = true;
                        rect = _mark;
                    }
                    else
                    {
                        venom |= kind == BattlePresentationCues.Venom;
                        bleed |= kind == BattlePresentationCues.Bleed;
                        fist |= kind == BattlePresentationCues.FistMark;
                        var label = kind == BattlePresentationCues.Venom ? _venom :
                            kind == BattlePresentationCues.FistMark ? _fist : _bleed;
                        label.SetText("{0}", stacks);
                        rect = (RectTransform)label.transform.parent;
                    }
                    rect.anchoredPosition = new(x, 0);
                    x += Size + Gap;
                }
                _mark.gameObject.SetActive(mark);
                _venom.transform.parent.gameObject.SetActive(venom);
                _bleed.transform.parent.gameObject.SetActive(bleed);
                _fist.transform.parent.gameObject.SetActive(fist);
                for (int i = used; i < _controls.Count; ++i)
                {
                    _controls[i].enabled = false;
                }
            }
        }

        internal void Refresh(Camera camera, BattlePresentation presentation)
        {
            var views = presentation.Entities;
            var viewport = camera.pixelRect;
            for (int slot = 0; slot < Plates.Length; ++slot)
            {
                var plate = Plates[slot];
                var hero = views.HeroAt(slot);
                var screen = camera.WorldToScreenPoint(hero.Pose.Anchor(2.6f));
                bool visible = !hero.Hidden && screen.z > 0 && viewport.Contains(screen);
                if (plate.gameObject.activeSelf != visible)
                {
                    plate.gameObject.SetActive(visible);
                }
                if (visible)
                {
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(_body, screen, null, out var point);
                    plate.anchoredPosition = point;
                    _statuses[slot].Refresh(hero);
                    var bar = _healthBars[slot];
                    int seconds = hero.RespawnSeconds;
                    var label = _respawnLabels[slot];
                    label.gameObject.SetActive(seconds > 0);
                    bar.Track.SetActive(seconds == 0);
                    var channel = _channelBars[slot];
                    channel.parent.gameObject.SetActive(hero.ChannelRemaining > 0);
                    if (channel.anchorMax.x != hero.ChannelRemaining)
                    {
                        channel.anchorMax = new(hero.ChannelRemaining, 1);
                    }
                    var mana = _manaBars[slot];
                    mana.parent.gameObject.SetActive(seconds == 0);
                    if (seconds > 0)
                    {
                        label.SetText("Respawn {0}s", seconds);
                        continue;
                    }
                    bar.Refresh(hero);
                    float fraction = hero.ManaFraction;
                    if (mana.anchorMax.x != fraction)
                    {
                        mana.anchorMax = new(fraction, 1);
                    }
                }
            }
            int count = 0;
            foreach (var unit in views.Summons)
            {
                if (count == _summons.Count)
                {
                    var rect = Create(Plates[0].parent, "Summon", new(.5f, .5f), Vector2.zero, new(BarWidth, 10));
                    _summons.Add((rect, new BattleHealthBar(ResourceBar(rect, "Health", 5, 6, Color.white)), new StatusRow(_layout, rect)));
                }
                var (plate, bar, statuses) = _summons[count++];
                unit.Plate = plate;
                var screen = camera.WorldToScreenPoint(unit.Pose.Anchor(1.65f));
                bool visible = unit.Root.gameObject.activeSelf && screen.z > 0 && viewport.Contains(screen);
                plate.gameObject.SetActive(visible);
                if (!visible) continue;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_body, screen, null, out var point);
                plate.anchoredPosition = point;
                bar.Health.color = _healthBars[unit.Owner.Slot].Health.color;
                bar.Refresh(unit);
                statuses.Refresh(unit);
            }
            for (int i = count; i < _summons.Count; ++i) _summons[i].plate.gameObject.SetActive(false);
            _floatingText.Refresh(camera, presentation);
        }

        internal void HideFloatingText() => _floatingText.HideUnused();
    }
}
