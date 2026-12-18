#if UNITY_EDITOR || DEVELOPMENT_BUILD
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.DE.Client.UI
{
    /// <summary>调试层全屏图表。两个网络页面互斥，共用时轴、网格和鼠标穿透规则。</summary>
    public abstract class NetworkGraphPanel : Graphic
    {
        private const int Seconds = 12;
        private const int SamplesPerSecond = 10;
        private const int Capacity = Seconds * SamplesPerSecond + 2;
        private const float Margin = 20;
        protected virtual float HeaderHeight => 144;
        protected virtual float FooterHeight => 118;
        private const float AxisWidth = 62;
        private const int GridDivisions = 4;
        protected const float Missing = float.NaN;

        protected static readonly Color32[] Palette =
        {
            new Color32(92, 230, 202, 255),
            new Color32(255, 192, 102, 255),
            new Color32(138, 179, 255, 255),
            new Color32(250, 153, 196, 255)
        };
        protected static readonly Color32 Muted = new Color32(212, 227, 242, 255);
        private static readonly Color32 Grid = new Color32(183, 213, 242, 55);
        private static readonly Color32 Axis = new Color32(183, 213, 242, 120);
        private static readonly Color32 Backdrop = new Color32(0, 0, 0, 217);
        private readonly double[] _times = new double[Capacity];
        private int _next;
        private int _count;
        private double _nextSample;
        private TMP_FontAsset _font;
        private Plot[] _plots;
        protected static NetworkGraphPanel Current { get; private set; }

        public static T Open<T>() where T : NetworkGraphPanel
        {
            if (Current != null) Current.Close();
            var node = new GameObject(typeof(T).Name, typeof(RectTransform), typeof(CanvasRenderer), typeof(CanvasGroup));
            node.transform.SetParent(UIModule.Instance.DebugInfoLayerNode.transform, false);
            node.transform.SetAsFirstSibling();
            var group = node.GetComponent<CanvasGroup>();
            group.ignoreParentGroups = true;
            group.blocksRaycasts = false;
            var panel = node.AddComponent<T>();
            Current = panel;
            return panel;
        }

        public void Close()
        {
            if (Current == this) Current = null;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        protected override void OnDestroy()
        {
            if (Current == this) Current = null;
            base.OnDestroy();
        }

        // 纵轴至少覆盖指定范围，超出时按当前可见窗口扩展。缺失数据断线，不用零代替。
        protected sealed class Plot
        {
            internal Rect Chart;
            internal readonly TMP_Text Title;
            internal readonly TMP_Text[] TimeAxis = new TMP_Text[GridDivisions + 1];
            internal readonly TMP_Text[] ValueAxis = new TMP_Text[GridDivisions + 1];
            internal readonly string[] Formats;
            internal readonly string[] Empty;
            internal readonly float Floor;
            internal readonly float Ceiling;
            internal readonly float[,] Values;
            internal readonly TMP_Text[] Readings;
            // 只在图例末尾显示的附加读数，不参与历史采样和纵轴缩放。
            internal TMP_Text ExtraReading;
            internal bool IntegerGrid;
            internal float Min;
            internal float Max;

            public Plot(NetworkGraphPanel panel, string title, float floor, float ceiling, string format, params string[] names)
            {
                Floor = floor;
                Ceiling = ceiling;
                Values = new float[names.Length, Capacity];
                Readings = new TMP_Text[names.Length];
                Formats = new string[names.Length];
                Empty = new string[names.Length];
                Title = panel.Label(title, 19, Color.white);
                for (int i = 0; i < names.Length; ++i)
                {
                    Formats[i] = names[i] + "  " + format;
                    Empty[i] = names[i] + "  --";
                    Readings[i] = panel.Label("", 19, Palette[i], TextAlignmentOptions.Right);
                }
                for (int i = 0; i <= GridDivisions; ++i)
                {
                    int secondsAgo = Seconds * (GridDivisions - i) / GridDivisions;
                    var alignment = i == 0 ? TextAlignmentOptions.Left
                        : i == GridDivisions ? TextAlignmentOptions.Right : TextAlignmentOptions.Center;
                    TimeAxis[i] = panel.Label(secondsAgo == 0 ? "Now" : $"-{secondsAgo}s", 15, Muted, alignment);
                    ValueAxis[i] = panel.Label("", 16, Muted, TextAlignmentOptions.Right);
                }
            }

            // 图表与文字使用同一套左上角坐标，只有画布尺寸改变才重新布局。
            internal void Layout(float left, float top, float width, float height)
            {
                Chart = new Rect(left + AxisWidth, top + 36, width - AxisWidth - 12, height - 66);
                float titleWidth = Mathf.Min(266, width * .37f);
                Place(Title, left + 12, top, titleWidth - 12, 34);
                int columns = Readings.Length + (ExtraReading != null ? 1 : 0);
                float step = (width - titleWidth - 12) / columns;
                for (int i = 0; i < columns; ++i)
                {
                    var label = i < Readings.Length ? Readings[i] : ExtraReading;
                    Place(label, left + titleWidth + i * step, top, step - 4, 34);
                }
                for (int i = 0; i <= GridDivisions; ++i)
                {
                    float fraction = (float)i / GridDivisions;
                    float x = Mathf.Clamp(Chart.xMin + Chart.width * fraction - 24, Chart.xMin, Chart.xMax - 48);
                    Place(TimeAxis[i], x, Chart.yMax + 1, 48, 21);
                    Place(ValueAxis[i], left, Chart.yMax - Chart.height * fraction - 10, AxisWidth - 8, 20);
                }
            }

            public void Record(int index, float a, float b = Missing, float c = Missing, float d = Missing)
            {
                for (int i = 0; i < Readings.Length; ++i)
                {
                    float value = i == 0 ? a : i == 1 ? b : i == 2 ? c : d;
                    Values[i, index] = value;
                    if (float.IsNaN(value))
                    {
                        Readings[i].text = Empty[i];
                    }
                    else
                    {
                        Readings[i].SetText(Formats[i], value);
                    }
                }
            }
        }

        protected void InitializeGraph(TMP_FontAsset font)
        {
            _font = font;
            raycastTarget = false;
            rectTransform.anchorMin = Vector2.zero;
            rectTransform.anchorMax = Vector2.one;
            rectTransform.pivot = new Vector2(0, 1);
            rectTransform.offsetMin = rectTransform.offsetMax = Vector2.zero;

            _plots = CreatePlots();
            Layout();
            Sample(Time.realtimeSinceStartupAsDouble);
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            if (_plots != null)
            {
                Layout();
            }
        }

        private void Layout()
        {
            var size = rectTransform.rect.size;
            // 左上角由框架的 FPS 和内存读数占用。
            float left = Mathf.Max(270, (size.x - 980) * .5f);
            float summary = Mathf.Min(980, size.x - left - Margin);
            LayoutLabels(left, summary, size);
            int columns = size.x >= 1440 || size.y < 1050 ? 2 : 1;
            float width = (size.x - Margin) / columns - Margin;
            float height = (size.y - HeaderHeight - FooterHeight) / (_plots.Length / columns);
            for (int i = 0; i < _plots.Length; ++i)
            {
                _plots[i].Layout(Margin + i % columns * (width + Margin), HeaderHeight + i / columns * height, width, height);
            }
        }

        protected static void Place(TMP_Text label, float x, float y, float width, float height)
        {
            label.rectTransform.anchoredPosition = new Vector2(x, -y);
            label.rectTransform.sizeDelta = new Vector2(width, height);
        }

        protected TMP_Text Label(string text, int size, Color32 tint, TextAlignmentOptions alignment = TextAlignmentOptions.Left)
        {
            var node = new GameObject("Label", typeof(RectTransform));
            node.transform.SetParent(transform, false);
            var label = node.AddComponent<TextMeshProUGUI>();
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            label.font = _font;
            label.fontSize = size;
            label.fontSizeMax = size;
            label.fontSizeMin = 13;
            label.enableAutoSizing = true;
            label.color = tint;
            label.alignment = alignment;
            label.enableWordWrapping = false;
            label.raycastTarget = false;
            label.text = text;
            return label;
        }

        protected void LateUpdate()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (_plots != null && now >= _nextSample)
            {
                Sample(now);
            }
        }

        protected abstract Plot[] CreatePlots();
        protected abstract void LayoutLabels(float left, float summary, Vector2 size);
        protected abstract void Record(Plot[] plots, int index);

        private void Sample(double now)
        {
            // 卡顿后只采一次真实状态。保留样本时间，跨长间隔不插值。
            const double interval = 1.0 / SamplesPerSecond;
            _nextSample = now - _nextSample >= interval ? now + interval : _nextSample + interval;
            _times[_next] = now;
            Record(_plots, _next);
            _next = (_next + 1) % Capacity;
            _count = Mathf.Min(_count + 1, Capacity);
            while (now - _times[Oldest] > Seconds)
            {
                --_count;
            }
            foreach (var plot in _plots)
            {
                UpdateBounds(plot);
            }
            SetVerticesDirty();
        }

        private int Oldest => (_next + Capacity - _count) % Capacity;

        private void UpdateBounds(Plot plot)
        {
            float min = plot.Floor;
            float max = plot.Ceiling;
            for (int i = 0; i < _count; ++i)
            {
                int index = (Oldest + i) % Capacity;
                for (int j = 0; j < plot.Readings.Length; ++j)
                {
                    float value = plot.Values[j, index];
                    if (value < min)
                    {
                        min = Mathf.Floor(value);
                    }
                    if (value > max)
                    {
                        max = Mathf.Ceil(value);
                    }
                }
            }
            // 有正负值的帧差图以零为中线，四等分后仍使用整数帧刻度。
            if (plot.Floor < 0)
            {
                max = Mathf.Ceil(Mathf.Max(-min, max) / 2) * 2;
                min = -max;
            }
            else if (plot.IntegerGrid)
            {
                max = min + Mathf.Ceil((max - min) / GridDivisions) * GridDivisions;
            }
            if (min != plot.Min || max != plot.Max)
            {
                plot.Min = min;
                plot.Max = max;
                for (int i = 0; i <= GridDivisions; ++i)
                {
                    float value = Mathf.Lerp(min, max, (float)i / GridDivisions);
                    plot.ValueAxis[i].text = value.ToString(plot.Floor > 0 ? "0.000" : "0.##");
                }
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (_count == 0)
            {
                return;
            }
            // 面板、网格和折线共用一个 UI 网格。左上角为原点，向下为负 Y。
            var size = rectTransform.rect.size;
            Box(mesh, 0, 0, size.x, size.y, Backdrop);
            Box(mesh, 0, 0, size.x, 3, Palette[0]);
            double now = _times[(_next + Capacity - 1) % Capacity];
            float pixel = 1f / canvas.scaleFactor;
            foreach (var plot in _plots)
            {
                var chart = plot.Chart;
                // 边框和网格先于曲线绘制。每条线占一个屏幕像素，缩放后也能看到完整边框。
                for (int i = 0; i <= GridDivisions; ++i)
                {
                    float fraction = (float)i / GridDivisions;
                    bool edge = i == 0 || i == GridDivisions;
                    bool baseline = plot.Floor != 0 && i == GridDivisions / 2;
                    float x = chart.xMin + chart.width * fraction;
                    float y = chart.yMax - chart.height * fraction;
                    Box(mesh, x - pixel / 2, chart.yMin, pixel, chart.height, edge ? Axis : Grid);
                    Box(mesh, chart.xMin, y - pixel / 2, chart.width, pixel, edge || baseline ? Axis : Grid);
                }
                for (int j = 0; j < plot.Readings.Length; ++j)
                {
                    Vector2 previous = default;
                    double last = double.NegativeInfinity;
                    for (int i = 0; i < _count; ++i)
                    {
                        int index = (Oldest + i) % Capacity;
                        float value = plot.Values[j, index];
                        if (float.IsNaN(value))
                        {
                            last = double.NegativeInfinity;
                            continue;
                        }
                        double time = _times[index];
                        float x = chart.xMax - (float)((now - time) / Seconds) * chart.width;
                        var point = new Vector2(x, Y(plot, value));
                        if (time - last <= 2.5 / SamplesPerSecond)
                        {
                            var delta = point - previous;
                            var normal = new Vector2(-delta.y, delta.x).normalized;
                            Quad(mesh, previous + normal, point + normal, point - normal, previous - normal, Palette[j]);
                        }
                        if (i == _count - 1)
                        {
                            Box(mesh, x - 2, -point.y - 2, 4, 4, Palette[j]);
                        }
                        previous = point;
                        last = time;
                    }
                }
            }
        }

        private static float Y(Plot plot, float value)
            => -plot.Chart.y - plot.Chart.height * (plot.Max - value) / (plot.Max - plot.Min);

        private static void Box(VertexHelper mesh, float x, float top, float width, float height, Color32 tint)
        {
            Quad(mesh, new Vector2(x, -top), new Vector2(x + width, -top),
                new Vector2(x + width, -top - height), new Vector2(x, -top - height), tint);
        }

        private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 tint)
        {
            int first = mesh.currentVertCount;
            mesh.AddVert(a, tint, Vector2.zero);
            mesh.AddVert(b, tint, Vector2.zero);
            mesh.AddVert(c, tint, Vector2.zero);
            mesh.AddVert(d, tint, Vector2.zero);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
        }
    }
}
#endif
