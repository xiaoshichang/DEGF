using UnityEngine;
using UnityEngine.UI;
using static Moba.Client.PanelLayout;

namespace Moba.Client
{
    /// <summary>头顶状态牌和属性详情共用的生命与护盾条。</summary>
    internal sealed class BattleHealthBar
    {
        internal readonly GameObject Track;
        internal readonly Image Health;
        private readonly RectTransform _universal;
        private readonly RectTransform _physical;
        private readonly RectTransform _magical;
        private (float, float, float, float) _last;

        internal BattleHealthBar(RectTransform health)
        {
            var track = health.parent;
            Track = track.gameObject;
            Health = health.GetComponent<Image>();
            _universal = Segment("Universal Shield", new Color32(227, 234, 242, 255));
            _physical = Segment("Physical Shield", new Color32(255, 171, 42, 255));
            _magical = Segment("Magical Shield", new Color32(185, 118, 255, 255));

            RectTransform Segment(string name, Color32 color)
            {
                var rect = Create(track, name, Vector2.zero, Vector2.zero, Vector2.zero);
                Fill(rect, color);
                return rect;
            }
        }

        internal void Refresh(BattleHeroPresentation heroes, int slot)
        {
            var ends = heroes.HealthBarEnds(slot);
            if (_last == ends)
            {
                return;
            }
            _last = ends;
            Health.rectTransform.anchorMax = new(ends.Health, 1);
            PlaceSegment(_universal, ends.Health, ends.Universal);
            PlaceSegment(_physical, ends.Universal, ends.Physical);
            PlaceSegment(_magical, ends.Physical, ends.Magical);
        }

        private static void PlaceSegment(RectTransform segment, float start, float end)
        {
            segment.anchorMin = new(start, 0);
            segment.anchorMax = new(end, 1);
        }
    }
}
