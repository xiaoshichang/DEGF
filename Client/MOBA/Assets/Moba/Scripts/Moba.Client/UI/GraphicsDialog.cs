using System;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Moba.Client.PanelLayout;

namespace Moba.Client
{
    internal sealed class GraphicsDialog : MonoBehaviour
    {
        private static readonly Color Gold = new Color32(255, 219, 152, 255);
        private static readonly Color Navy = new Color32(18, 42, 61, 255);
        private static readonly Color Selected = new Color32(17, 125, 132, 255);
        private RectTransform _graphicsOverlay;
        private RectTransform _graphicsCard;

        private PanelLayout _layout;
        private Action<RectTransform, UIActionSet> _addActions;

        internal static void Bind(PanelLayout layout, UIActionSet actions)
        {
            var button = Create(layout.Body, "Graphics", Vector2.right, new(-104, 38), new(168, 64));
            Bind(layout, actions, button, "GRAPHICS", null);
        }

        internal static void Bind(PanelLayout layout, UIActionSet actions, RectTransform rect, string caption,
            Action<RectTransform, UIActionSet> addActions)
        {
            var dialog = layout.gameObject.AddComponent<GraphicsDialog>();
            dialog._layout = layout;
            dialog._addActions = addActions;
            actions.Bind("Graphics", dialog.ButtonLabel(rect, caption, Navy, Gold), dialog.OpenSettings, "<Keyboard>/f2");
        }

        private Button ButtonLabel(RectTransform rect, string text, Color background, Color foreground)
        {
            var surface = Fill(rect, background);
            surface.raycastTarget = true;
            _layout.Label(rect, text, 22, foreground);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            return button;
        }

        private void OnDisable() => CloseSettings();

        private void AlignGraphicsCard()
        {
            _graphicsCard.localScale = _layout.Body.localScale;
            _graphicsCard.anchoredPosition = _layout.Body.anchoredPosition;
        }

        private void OpenSettings()
        {
            var center = new Vector2(.5f, .5f);
            _graphicsOverlay = Create(UIModule.Instance.DialogLayerNode.transform, "Graphics", center, Vector2.zero, Vector2.zero);
            _graphicsOverlay.anchorMin = Vector2.zero;
            _graphicsOverlay.anchorMax = Vector2.one;
            Fill(_graphicsOverlay, new Color32(2, 10, 18, 190)).raycastTarget = true;
            var actions = _graphicsOverlay.gameObject.AddComponent<UIActionSet>();
            _graphicsCard = Create(_graphicsOverlay, "Settings", center, Vector2.zero, new(860, 548));
            _layout.Changed += AlignGraphicsCard;
            AlignGraphicsCard();
            Fill(_graphicsCard, new Color32(10, 27, 45, 255));
            Fill(Create(_graphicsCard, "Accent", center, new(0, 271), new(860, 6)), Gold);

            var module = QualityModule.Instance;
            var draft = module.Current;
            var rates = module.FrameRates;
            var levels = new Button[4];
            var frames = new Button[rates.Count];

            RectTransform Row(string name, float x, float y, float width, float height = 72)
                => Create(_graphicsCard, name, center, new(x, y), new(width, height));

            void Title(string text, float y, float size, Color color)
            {
                _layout.Label(Row(text, 0, y, 776, 44), text, size, color).alignment = TextAlignmentOptions.Left;
            }

            string Fps(int rate) => rate == 0 ? "VSync" : $"{rate} FPS";

            void Refresh()
            {
                for (int i = 0; i < levels.Length; i++)
                    levels[i].image.color = (int)draft.Level == i ? Selected : Navy;
                for (int i = 0; i < rates.Count; i++)
                    frames[i].image.color = draft.Fps == rates[i] ? Selected : Navy;
            }

            Title("Graphics", 218, 36, Gold);
            _addActions?.Invoke(_graphicsCard, actions);
            Title($"Recommended    {module.Recommended.Level}   /   {Fps(module.Recommended.Fps)}", 159, 22, Color.white);
            Title("QUALITY", 97, 19, Gold);
            Title("FRAME RATE", -51, 19, Gold);
            for (int i = 0; i < levels.Length; i++)
            {
                var level = (GraphicsLevel)i;
                var rect = Row(level.ToString(), (i - 1.5f) * 198, 35, 182);
                levels[i] = ButtonLabel(rect, level.ToString(), Navy, Color.white);
                actions.Bind(level.ToString(), levels[i], () => { draft.Level = level; Refresh(); });
            }
            float step = 792f / rates.Count;
            for (int i = 0; i < rates.Count; i++)
            {
                int rate = rates[i];
                var rect = Row(Fps(rate), (i + .5f) * step - 396, -111, step - 16);
                frames[i] = ButtonLabel(rect, Fps(rate), Navy, Color.white);
                actions.Bind(Fps(rate), frames[i], () => { draft.Fps = rate; Refresh(); });
            }
            Refresh();

            actions.Bind("Reset", ButtonLabel(Row("Reset", -286, -210, 204), "Reset", Navy, Gold), () =>
            {
                draft = module.Recommended;
                Refresh();
            });
            actions.Bind("Cancel", ButtonLabel(Row("Cancel", 63, -210, 206), "Cancel", Navy, Color.white),
                CloseSettings, "<Keyboard>/escape");
            actions.Bind("Apply", ButtonLabel(Row("Apply", 286, -210, 204), "Apply", Gold, Navy), () =>
            {
                module.Apply(draft.Level, draft.Fps);
                CloseSettings();
            }, "<Keyboard>/f10");
        }

        private void CloseSettings()
        {
            if (_graphicsOverlay == null)
            {
                return;
            }
            _layout.Changed -= AlignGraphicsCard;
            _graphicsOverlay.gameObject.SetActive(false);
            Destroy(_graphicsOverlay.gameObject);
            _graphicsOverlay = _graphicsCard = null;
        }
    }
}
