using System.Collections.Generic;
using Moba.Battle;
using TMPro;
using UnityEngine;
using static Moba.Client.PanelLayout;
using static Moba.Client.RoomActions;

namespace Moba.Client
{
    /// <summary>按席位管理英雄头顶状态牌。选敌和目标标记复用同一组投影节点。</summary>
    internal sealed class BattleHeroBillboards
    {
        internal readonly RectTransform[] Plates = new RectTransform[BattleSeat.Capacity];
        private readonly TMP_Text[] _names = new TMP_Text[BattleSeat.Capacity];
        private readonly BattleHealthBar[] _healthBars = new BattleHealthBar[BattleSeat.Capacity];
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
                var plate = Create(billboards, $"Hero {slot + 1}", center, Vector2.zero, new(172, 26));
                plate.pivot = new(.5f, 0);
                Fill(plate, navy);
                var label = layout.Label(plate, "", 18, Color.white);
                ConfigureName(label);
                _names[slot] = label;
                label.rectTransform.anchoredPosition = new Vector2(0, 5);
                var track = Create(plate, "Health", new(.5f, 0), new(0, 7), new(90, 8));
                Fill(track, new Color32(3, 11, 20, 255));
                var bar = Create(track, "Current", Vector2.zero, Vector2.zero, Vector2.zero);
                Fill(bar, Color.white);
                _healthBars[slot] = new BattleHealthBar(bar);
                var timer = layout.Label(plate, "", 17, gold);
                timer.rectTransform.anchoredPosition = new Vector2(0, -17);
                _respawnLabels[slot] = timer;
                plate.gameObject.SetActive(false);
                Plates[slot] = plate;
            }

            _floatingText = new BattleFloatingText(layout, Plates);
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
                plate.sizeDelta = new(Mathf.Max(98, width + 12), 36);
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

        internal void Refresh(Camera camera, BattlePresentation presentation)
        {
            var views = presentation.Heroes;
            var viewport = camera.pixelRect;
            for (int slot = 0; slot < Plates.Length; ++slot)
            {
                var plate = Plates[slot];
                var screen = camera.WorldToScreenPoint(views.HeroPosition(slot) + Vector3.up * (2.6f * views.HeroScale(slot)));
                bool visible = screen.z > 0 && viewport.Contains(screen);
                if (plate.gameObject.activeSelf != visible)
                {
                    plate.gameObject.SetActive(visible);
                }
                if (visible)
                {
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(_body, screen, null, out var point);
                    plate.anchoredPosition = point;
                    var bar = _healthBars[slot];
                    int seconds = views.RespawnSeconds(slot);
                    var label = _respawnLabels[slot];
                    label.gameObject.SetActive(seconds > 0);
                    bar.Track.SetActive(seconds == 0);
                    if (seconds > 0)
                    {
                        label.SetText("Respawn {0}s", seconds);
                        continue;
                    }
                    bar.Refresh(views, slot);
                }
            }
            _floatingText.Refresh(presentation.Events);
        }

        internal void HideFloatingText() => _floatingText.HideUnused();
    }
}
