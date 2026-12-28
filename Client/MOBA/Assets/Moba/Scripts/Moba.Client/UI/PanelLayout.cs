using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Moba.Client
{
    internal sealed class PanelLayout : MonoBehaviour
    {
        private Vector2 _designSize;
        private Rect _safeArea;
        private bool _stretch;

        internal RectTransform Body { get; private set; }
        internal TMP_Text Status { get; private set; }
        internal event Action Changed;

        internal static PanelLayout Attach(GameObject owner, bool stretch = false)
        {
            var layout = owner.AddComponent<PanelLayout>();
            layout.Body = (RectTransform)owner.transform.Find("Body");
            layout._designSize = layout.Body.sizeDelta;
            layout.Status = layout.Find<TMP_Text>("Status");
            layout._stretch = stretch;

            // 在复制房间行和席位前扩展按钮热区，最紧的席位行距为 72。
            if (!stretch)
            {
                foreach (var button in layout.Body.GetComponentsInChildren<Button>(true))
                {
                    var graphic = button.targetGraphic;
                    float padding = Mathf.Min(0, (graphic.rectTransform.rect.height - 70) * .5f);
                    graphic.raycastPadding = new Vector4(0, padding, 0, padding);
                }
            }
            layout.UpdateLayout();
            return layout;
        }

        internal T Find<T>(string path) where T : Component => Body.Find(path).GetComponent<T>();

        internal static RectTransform Create(Transform parent, string name, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = size;
            Place(rect, anchor, offset);
            return rect;
        }

        internal static void Place(RectTransform rect, Vector2 anchor, Vector2 offset)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = offset;
        }

        internal static Image Fill(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        internal TMP_Text Label(RectTransform parent, string text, float size, Color color, float offset = 0)
        {
            var area = parent.rect.size;
            if (offset != 0)
            {
                area.x *= .5f;
            }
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

        internal Button ButtonLabel(RectTransform rect, string text, Color background, Color foreground)
        {
            var surface = Fill(rect, background);
            surface.raycastTarget = true;
            Label(rect, text, 22, foreground);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            return button;
        }

        private void LateUpdate() => UpdateLayout();

        private void OnRectTransformDimensionsChange()
        {
            if (Body != null)
            {
                UpdateLayout();
            }
        }

        private void UpdateLayout()
        {
            // 全屏面板随框架 Canvas 缩放，将屏幕像素转换为面板坐标。
            var panel = ((RectTransform)transform).rect;
            var safe = Screen.safeArea;
            if (panel.width <= 0 || panel.height <= 0 || safe.width <= 0 || safe.height <= 0)
            {
                return;
            }
            var units = new Vector2(panel.width / Screen.width, panel.height / Screen.height);
            var area = new Rect(panel.min + safe.position * units, safe.size * units);
            if (area == _safeArea)
            {
                return;
            }
            _safeArea = area;
            float scale = Mathf.Min(area.width / _designSize.x, area.height / _designSize.y);
            Body.anchoredPosition = area.center;
            Body.localScale = Vector3.one * scale;
            if (_stretch)
            {
                Body.sizeDelta = new Vector2(Mathf.Max(_designSize.x, area.width / scale), _designSize.y);
            }
            Changed?.Invoke();
        }
    }
}
