using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using static Moba.Client.PanelLayout;

namespace Moba.Client
{
    /// <summary>头像持有按下的触点。详情只读表现层的当前样本，不参与射线检测。</summary>
    internal sealed class BattleAttributePreview : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        internal static readonly Color32 HealthColor = new(102, 228, 157, 255);
        internal static readonly Color32 ManaColor = new(106, 193, 255, 255);
        private static readonly Color32 Gold = new(255, 219, 152, 255);
        private static readonly Color32 Muted = new(173, 199, 220, 255);
        private static readonly Vector2 Center = new(.5f, .5f);
        private static readonly string[] Labels =
        {
            "Attack damage", "Ability power", "Attack speed bonus", "Attack interval", "Attack windup", "Attack range",
            "Armor", "Magic resist", "Tenacity", "Healing received", "Move speed", "Collision radius"
        };

        private readonly TMP_Text[] _values = new TMP_Text[Labels.Length];
        private readonly decimal[] _last = new decimal[Labels.Length];
        private TMP_Text _title;
        private TMP_Text _health;
        private TMP_Text _mana;
        private BattleHealthBar _healthBar;
        private RectTransform _manaBar;
        private GameObject _panel;
        private BattleInputController _controls;
        private BattleHeroPresentation _heroes;
        private int? _pointer;
        private (int Current, int Max) _lastHealth, _lastMana;
        private bool _first;

        internal void Build(PanelLayout layout)
        {
            var panel = Create(layout.Body, "Hero details", Center, new(0, 60), new(736, 414));
            _panel = panel.gameObject;
            _panel.SetActive(false);
            Fill(panel, new Color32(8, 22, 37, 247));
            Fill(Create(panel, "Accent", Center, new(0, 206), new(736, 2)), Gold);
            _title = Text(layout, panel, "", -124, 172, 432, 28, Gold);
            _title.richText = false;
            Text(layout, panel, "HERO STATS", 227, 172, 226, 19, Muted, true);

            _health = Resource(layout, panel, "HEALTH", -180, HealthColor, out var health);
            _healthBar = new BattleHealthBar(health);
            _mana = Resource(layout, panel, "MANA", 180, ManaColor, out _manaBar);
            for (int i = 0; i < Labels.Length; ++i)
            {
                float x = i < 6 ? -180 : 180;
                float y = 40 - (i % 6) * 40;
                if (i % 2 == 0)
                {
                    Fill(Create(panel, "Row", Center, new(x, y), new(344, 40)), new Color32(38, 64, 86, 110));
                }
                Text(layout, panel, Labels[i], x - 66, y, 188, 19, Muted);
                _values[i] = Text(layout, panel, "", x + 96, y, 128, 20, Color.white, true);
            }
        }

        private static TMP_Text Text(PanelLayout layout, RectTransform parent, string text, float x, float y,
            float width, float size, Color color, bool right = false)
        {
            var label = layout.Label(parent, text, size, color);
            label.rectTransform.anchoredPosition = new(x, y);
            label.rectTransform.sizeDelta = new(width, 36);
            label.alignment = right ? TextAlignmentOptions.Right : TextAlignmentOptions.Left;
            label.enableWordWrapping = false;
            label.enableAutoSizing = true;
            label.fontSizeMin = 12;
            label.fontSizeMax = size;
            return label;
        }

        private static TMP_Text Resource(PanelLayout layout, RectTransform parent, string name, float x, Color color, out RectTransform bar)
        {
            Text(layout, parent, name, x - 108, 118, 104, 18, color);
            var track = Create(parent, name, Center, new(x, 88), new(320, 9));
            Fill(track, new Color32(37, 58, 76, 255));
            bar = Create(track, "Current", Vector2.zero, Vector2.zero, Vector2.zero);
            Fill(bar, color);
            return Text(layout, parent, "", x + 57, 118, 206, 23, Color.white, true);
        }

        internal void Bind(BattleInputController controls, BattleHeroPresentation heroes, string heroName)
        {
            _controls = controls;
            _heroes = heroes;
            if (_controls != null)
            {
                _controls.Cancelled += Hide;
            }
            _title.text = heroName;
        }

        internal void Unbind()
        {
            Hide();
            if (_controls != null)
            {
                _controls.Cancelled -= Hide;
            }
            _controls = null;
            _heroes = null;
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (_pointer.HasValue || e.button != PointerEventData.InputButton.Left || _heroes == null || _controls?.CanControl == false)
            {
                return;
            }

            if (_controls?.Abilities?.SelectingAlly == true)
            {
                _controls.Abilities.BeginPick(e.pointerId, e.position, self: true);
                return;
            }
            _pointer = e.pointerId;
            _first = true;
            _panel.SetActive(true);
            Refresh();
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left && _controls?.Abilities?.SelectingAlly == true)
            {
                var abilities = _controls.Abilities;
                if (abilities.State.PointerId == e.pointerId && BattleAbilityButton.Cancelled(e))
                {
                    abilities.Cancel();
                }
                else
                {
                    bool outside = !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform, e.position);
                    abilities.EndPick(e.pointerId, e.position, outside);
                }
            }
            if (_pointer == e.pointerId && e.button == PointerEventData.InputButton.Left)
            {
                Hide();
            }
        }

        private void OnDisable() => Hide();

        private void Hide()
        {
            if (!_pointer.HasValue)
            {
                return;
            }
            _pointer = null;
            _panel.SetActive(false);
        }

        internal void Refresh()
        {
            if (!_pointer.HasValue)
            {
                return;
            }
            var a = _heroes.LocalAttributes;
            if (_first || _lastHealth != (a.Health, a.MaxHealth))
            {
                _lastHealth = (a.Health, a.MaxHealth);
                _health.text = $"{a.Health} / {a.MaxHealth}";
            }
            _healthBar.Refresh(_heroes, _heroes.LocalSlot);
            if (_first || _lastMana != (a.Mana, a.MaxMana))
            {
                _lastMana = (a.Mana, a.MaxMana);
                _mana.text = $"{a.Mana} / {a.MaxMana}";
                _manaBar.anchorMax = new((float)a.Mana / a.MaxMana, 1);
            }
            SetValue(0, a.AttackDamage);
            SetValue(1, a.AbilityPower);
            SetValue(2, a.AttackSpeedBonus.ToDecimal() * 100, "%");
            SetValue(3, a.AttackIntervalSeconds.ToDecimal(), " s");
            SetValue(4, a.AttackWindupSeconds.ToDecimal(), " s");
            SetValue(5, a.AttackRange.ToDecimal(), " m");
            SetValue(6, a.Armor);
            SetValue(7, a.MagicResist);
            SetValue(8, a.Tenacity.ToDecimal() * 100, "%");
            SetValue(9, a.HealingReceivedMultiplier.ToDecimal() * 100, "%");
            SetValue(10, a.MoveSpeed.ToDecimal(), " m/s");
            SetValue(11, a.CollisionRadius.ToDecimal(), " m");
            _first = false;
        }

        private void SetValue(int index, decimal value, string suffix = "")
        {
            if (!_first && value == _last[index])
            {
                return;
            }
            _last[index] = value;
            _values[index].text = value.ToString("0.####", CultureInfo.InvariantCulture) + suffix;
        }
    }
}
