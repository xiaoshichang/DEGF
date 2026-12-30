using System.Collections.Generic;
using Moba.Battle;
using TMPro;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>每个可见单位有一个跟随模型的局部画布原点。文字只在这个原点附近运动，始终朝向镜头。</summary>
    internal sealed class BattleFloatingText
    {
        private readonly PanelLayout _layout;
        private readonly RectTransform[] _origins = new RectTransform[BattleSeat.Capacity + BattleSummonSystem.Capacity];
        private readonly List<(TMP_Text Text, BattleEvent Event)>[] _labels = new List<(TMP_Text, BattleEvent)>[BattleSeat.Capacity + BattleSummonSystem.Capacity];
        private readonly int[] _visible = new int[BattleSeat.Capacity + BattleSummonSystem.Capacity];
        private readonly int[] _used = new int[BattleSeat.Capacity + BattleSummonSystem.Capacity];
        private Material _outlinedFont;

        internal BattleFloatingText(PanelLayout layout, RectTransform billboards)
        {
            _layout = layout;
            for (int slot = 0; slot < _origins.Length; ++slot)
            {
                _origins[slot] = PanelLayout.Create(billboards, $"Feedback {slot + 1}", new(.5f, .5f), Vector2.zero, Vector2.zero);
            }
        }

        internal void Refresh(Camera camera, BattlePresentation presentation)
        {
            var events = presentation.Events;
            var items = events.Active;
            for (int i = 0; i < items.Count; ++i)
            {
                var feedback = items[i];
                if (!presentation.Entities.TryView(feedback.Event.Target, out var view) || !view.Root.gameObject.activeSelf)
                {
                    continue;
                }
                int slot = view is BattlePresentationHeroView hero ? hero.Slot : ((BattlePresentationSummonView)view).DisplayIndex + BattleSeat.Capacity;
                var origin = _origins[slot];
                if (_used[slot] == 0)
                {
                    // 使用本帧最终显示位置，包含本人预测、位置校正、远端插值和模型缩放。
                    var screen = camera.WorldToScreenPoint(view.Pose.Anchor(1.1f));
                    if (screen.z <= 0 || !camera.pixelRect.Contains(screen))
                    {
                        continue;
                    }
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(_layout.Body, screen, null, out var point);
                    origin.anchoredPosition = point;
                }
                int index = _used[slot]++;
                var labels = _labels[slot] ??= new List<(TMP_Text, BattleEvent)>();
                if (index == labels.Count)
                {
                    labels.Add((CreateLabel(origin), default));
                }
                var (text, previous) = labels[index];
                if (!text.gameObject.activeSelf)
                {
                    text.gameObject.SetActive(true);
                }
                var item = feedback.Event;
                if (previous.Type != item.Type || previous.Amount != item.Amount)
                {
                    SetContent(text, item);
                    labels[index] = (text, item);
                }

                float progress = Mathf.Clamp01(feedback.Progress(events.Seconds));
                Animate(text, feedback, progress);
            }
            HideUnused();
        }

        private TMP_Text CreateLabel(RectTransform origin)
        {
            var label = _layout.Label(origin, "", 20, Color.white);
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Left;
            label.rectTransform.pivot = new Vector2(0, .5f);
            label.rectTransform.sizeDelta = new Vector2(240, 36);
            // 首个标签持有描边材质，其余标签与它同属面板对象池，共享材质。
            if (_outlinedFont == null)
            {
                label.outlineColor = new Color32(18, 22, 33, 255);
                label.outlineWidth = .18f;
                _outlinedFont = label.fontSharedMaterial;
                _layout.destroyCancellationToken.Register(() => Object.Destroy(_outlinedFont));
            }
            else
            {
                label.fontSharedMaterial = _outlinedFont;
            }
            return label;
        }

        private static void SetContent(TMP_Text text, BattleEvent item)
        {
            text.color = item.Type switch
            {
                BattleEventType.HealthLost => new Color32(255, 100, 90, 255),
                BattleEventType.Healed => BattleAttributePreview.HealthColor,
                BattleEventType.ManaRestored => BattleAttributePreview.ManaColor,
                _ => new Color32(227, 234, 242, 255)
            };
            text.fontSize = item.Type switch
            {
                BattleEventType.HealthLost or BattleEventType.Healed => 20,
                BattleEventType.ManaRestored => 18,
                _ => 16
            };
            text.text = item.Type switch
            {
                BattleEventType.DamageImmune => "Immune",
                BattleEventType.DamageBlocked => "Block",
                BattleEventType.HealthLost or BattleEventType.ShieldAbsorbed => $"-{item.Amount}",
                _ => $"+{item.Amount}"
            };
        }

        private static void Animate(TMP_Text text, in BattlePresentationEvents.Feedback feedback, float t)
        {
            var rect = text.rectTransform;
            rect.anchoredPosition = feedback.Position(t);

            // 快速弹出、回落到正常字号，末段淡出。只依赖播放时间，暂停和单步时保持一致。
            float scale = t < .1f ? Mathf.SmoothStep(.68f, 1.12f, t / .1f)
                : Mathf.SmoothStep(1.12f, 1, (t - .1f) / .2f);
            rect.localScale = Vector3.one * scale;
            text.alpha = 1 - Mathf.SmoothStep(0, 1, (t - .65f) / .35f);
        }

        internal void HideUnused()
        {
            for (int slot = 0; slot < _visible.Length; ++slot)
            {
                for (int i = _used[slot]; i < _visible[slot]; ++i)
                {
                    _labels[slot][i].Text.gameObject.SetActive(false);
                }
                _visible[slot] = _used[slot];
                _used[slot] = 0;
            }
        }
    }
}
