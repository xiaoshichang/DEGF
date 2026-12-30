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
        private readonly Image[] _statusIcons = new Image[BattleSeat.Capacity];
        private readonly TMP_Text[] _bleed = new TMP_Text[BattleSeat.Capacity];
        private readonly TMP_Text[] _stacks = new TMP_Text[BattleSeat.Capacity];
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
                var bubble = Create(plate, "Control", new(.5f, 1), new(0, 22), new(48, 42));
                _statusIcons[slot] = Fill(bubble, Color.white);
                _statusIcons[slot].enabled = false;
                var mark = Create(plate, "Stacks", new(1, 0), new(17, 13), new(23, 23));
                var lime = new Color32(185, 255, 97, 255);
                Fill(Create(mark, "Rim", center, new(0, 15), new(12, 4)), lime);
                Fill(Create(mark, "Neck", center, new(0, 11), new(8, 5)), new Color32(92, 148, 51, 255));
                Fill(mark, new Color32(22, 46, 35, 240));
                Fill(Create(mark, "Base", center, new(0, -10), new(21, 2)), lime);
                _stacks[slot] = layout.Label(mark, "", 18, lime);
                mark.gameObject.SetActive(false);
                var bleed = Create(plate, "Bleed", new(0, 0), new(-17, 13), new(23, 23));
                Fill(bleed, new Color32(78, 16, 25, 240));
                Fill(Create(bleed, "Tip", center, new(0, 10), new(10, 10)), new Color32(235, 64, 49, 255));
                bleed.GetChild(0).localRotation = Quaternion.Euler(0, 0, 45);
                _bleed[slot] = layout.Label(bleed, "", 18, new Color32(255, 183, 151, 255));
                bleed.gameObject.SetActive(false);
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
            var track = Create(plate, name, new(.5f, 0), new(0, y), new(90, height));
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

        // 锁定、追击、选敌提示跟在状态气泡上方，保留原有的血条点选区域。
        internal float Height(int slot)
        {
            var icon = _statusIcons[slot];
            var rect = icon.rectTransform;
            return Plates[slot].rect.height + (icon.enabled ? rect.anchoredPosition.y + rect.rect.yMax : 0);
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
                bool visible = screen.z > 0 && viewport.Contains(screen);
                if (plate.gameObject.activeSelf != visible)
                {
                    plate.gameObject.SetActive(visible);
                }
                if (visible)
                {
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(_body, screen, null, out var point);
                    plate.anchoredPosition = point;
                    var icon = _statusIcons[slot];
                    icon.sprite = hero.StatusIcon;
                    icon.enabled = icon.sprite != null;
                    var bleed = _bleed[slot];
                    bleed.transform.parent.gameObject.SetActive(hero.BleedStacks > 0);
                    if (hero.BleedStacks > 0)
                    {
                        bleed.SetText("{0}", hero.BleedStacks);
                    }
                    var stacks = _stacks[slot];
                    stacks.transform.parent.gameObject.SetActive(hero.MarkStacks > 0);
                    if (hero.MarkStacks > 0)
                    {
                        stacks.SetText("{0}", hero.MarkStacks);
                    }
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
            _floatingText.Refresh(camera, presentation);
        }

        internal void HideFloatingText() => _floatingText.HideUnused();
    }
}
