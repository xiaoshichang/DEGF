using System.Collections.Generic;
using Moba.Battle;
using TMPro;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>复用名牌投影和可见性，每个席位按需创建飘字，最新一条靠近血条。</summary>
    internal sealed class BattleFloatingText
    {
        private readonly PanelLayout _layout;
        private readonly RectTransform[] _plates;
        private readonly List<(TMP_Text Text, int Amount)>[] _labels = new List<(TMP_Text, int)>[BattleSeat.Capacity];
        private readonly int[] _visible = new int[BattleSeat.Capacity];
        private readonly int[] _used = new int[BattleSeat.Capacity];

        internal BattleFloatingText(PanelLayout layout, RectTransform[] plates)
        {
            _layout = layout;
            _plates = plates;
        }

        internal void Refresh(BattleEventPresentation presentation)
        {
            var items = presentation.Active;
            for (int i = items.Count - 1; i >= 0; --i)
            {
                var feedback = items[i];
                if (feedback.Event.Type is BattleEventType.Death or BattleEventType.Respawn) continue;
                int slot = feedback.Slot;
                if (!_plates[slot].gameObject.activeSelf) continue;
                int index = _used[slot]++;
                var labels = _labels[slot] ??= new List<(TMP_Text, int)>();
                if (index == labels.Count)
                {
                    var label = _layout.Label(_plates[slot], "", 25, Color.white);
                    label.fontStyle = FontStyles.Bold;
                    label.rectTransform.sizeDelta = new Vector2(240, 36);
                    labels.Add((label, 0));
                }
                var (text, previous) = labels[index];
                if (!text.gameObject.activeSelf) text.gameObject.SetActive(true);
                var item = feedback.Event;
                float progress = (float)(feedback.Age(presentation.Seconds) / BattleEventPresentation.Lifetime);
                text.rectTransform.anchoredPosition = new Vector2(0, 41 + 29 * index + 42 * progress);
                text.color = item.Type switch
                {
                    BattleEventType.HealthLost => new Color32(255, 100, 90, 255),
                    BattleEventType.Healed => BattleAttributePreview.HealthColor,
                    _ => new Color32(101, 194, 255, 255)
                };
                text.alpha = Mathf.Clamp01((1 - progress) * 3);
                bool loss = item.Type is BattleEventType.HealthLost or BattleEventType.ManaSpent;
                int amount = loss ? -item.Amount : item.Amount;
                if (item.Type is BattleEventType.DamageImmune or BattleEventType.DamageBlocked or BattleEventType.ShieldAbsorbed or BattleEventType.SkillHit)
                {
                    text.text = item.Type switch
                    {
                        BattleEventType.SkillHit => "HIT",
                        BattleEventType.DamageImmune => "Immune",
                        BattleEventType.DamageBlocked => "Block",
                        _ => $"Shield -{amount}"
                    };
                    labels[index] = (text, 0);
                }
                else if (previous != amount)
                {
                    text.text = amount.ToString("+0;-0");
                    labels[index] = (text, amount);
                }
            }
            HideUnused();
        }

        internal void HideUnused()
        {
            for (int slot = 0; slot < _visible.Length; ++slot)
            {
                for (int i = _used[slot]; i < _visible[slot]; ++i)
                    _labels[slot][i].Text.gameObject.SetActive(false);
                _visible[slot] = _used[slot];
                _used[slot] = 0;
            }
        }
    }
}
