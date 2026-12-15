using Assets.Scripts.DE.Client.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.Demo.Client.UI
{
    /// <summary>基础 Demo Loading 样式；外部传入 SpaceNo，视图不负责输入许可和加载流程。</summary>
    public sealed class DemoLoadingView : LoadingViewBase
    {
        private Text _Title;
        private Text _Percentage;
        private RectTransform _Fill;

        public override void Show(object args)
        {
            _EnsureView();
            _Title.text = args is int spaceNo ? "Loading Space " + spaceNo : "Loading";
            base.Show(args);
        }

        public override void SetProgress(float progress)
        {
            _EnsureView();
            base.SetProgress(progress);
            _Fill.anchorMax = new Vector2(Progress, 1.0f);
            _Percentage.text = Mathf.RoundToInt(Progress * 100.0f) + "%";
        }

        private void _EnsureView()
        {
            if (_Title != null)
            {
                return;
            }
            var background = gameObject.AddComponent<Image>();
            background.color = new Color(0.04f, 0.06f, 0.09f, 1.0f);
            background.raycastTarget = false;
            _Title = _CreateText("Title", new Vector2(0.0f, 60.0f), 30);
            _Percentage = _CreateText("Percentage", new Vector2(0.0f, -55.0f), 22);

            var track = new GameObject("ProgressTrack", typeof(RectTransform), typeof(Image));
            track.transform.SetParent(transform, false);
            var trackRect = track.GetComponent<RectTransform>();
            trackRect.anchorMin = trackRect.anchorMax = new Vector2(0.5f, 0.5f);
            trackRect.sizeDelta = new Vector2(600.0f, 16.0f);
            track.GetComponent<Image>().color = new Color(0.15f, 0.19f, 0.24f);
            track.GetComponent<Image>().raycastTarget = false;

            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(track.transform, false);
            _Fill = fill.GetComponent<RectTransform>();
            _Fill.anchorMin = Vector2.zero;
            _Fill.anchorMax = new Vector2(0.0f, 1.0f);
            _Fill.offsetMin = _Fill.offsetMax = Vector2.zero;
            fill.GetComponent<Image>().color = new Color(0.3f, 0.78f, 0.7f);
            fill.GetComponent<Image>().raycastTarget = false;
        }

        private Text _CreateText(string nodeName, Vector2 position, int fontSize)
        {
            var node = new GameObject(nodeName, typeof(RectTransform), typeof(Text));
            node.transform.SetParent(transform, false);
            var rect = node.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(800.0f, 70.0f);
            rect.anchoredPosition = position;
            var text = node.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }
    }
}
