#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Assets.Scripts.DE.Client.Network;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Moba.Client
{
    /// <summary>调试层中的只读网络面板。所有曲线共享单调时间轴，采样和绘制均独立于战斗推进。</summary>
    internal sealed class BattleNetworkPanel : Graphic
    {
        private const int Seconds = 12;
        private const int SamplesPerSecond = 10;
        private const int Capacity = Seconds * SamplesPerSecond + 2;
        private const float Margin = 20;
        private const float HeaderHeight = 144;
        private const float FooterHeight = 76;
        private const float AxisWidth = 62;
        private const int GridDivisions = 4;
        private const float Missing = float.NaN;

        private static readonly Color32[] Palette =
        {
            new Color32(92, 230, 202, 255),
            new Color32(255, 192, 102, 255),
            new Color32(138, 179, 255, 255)
        };
        private static readonly Color32 Muted = new Color32(212, 227, 242, 255);
        private static readonly Color32 Grid = new Color32(183, 213, 242, 55);
        private static readonly Color32 Axis = new Color32(183, 213, 242, 120);
        private static readonly Color32 Backdrop = new Color32(0, 0, 0, 217);
        private readonly double[] _times = new double[Capacity];
        private int _next;
        private int _count;
        private double _nextSample;
        private ClientBattle _battle;
        private NetworkClock _clock;
        private TMP_FontAsset _font;
        private TMP_Text _title;
        private TMP_Text _state;
        private TMP_Text _frames;
        private TMP_Text _inputs;
        private TMP_Text _stats;
        private Plot[] _plots;

        // 纵轴至少覆盖指定范围，超出时按当前可见窗口扩展。缺失数据断线，不用零代替。
        private sealed class Plot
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
            internal float Min;
            internal float Max;

            internal Plot(BattleNetworkPanel panel, string title, float floor, float ceiling, string format, params string[] names)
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
                float step = (width - titleWidth - 12) / Readings.Length;
                for (int i = 0; i < Readings.Length; ++i)
                {
                    Place(Readings[i], left + titleWidth + i * step, top, step - 4, 34);
                }
                for (int i = 0; i <= GridDivisions; ++i)
                {
                    float fraction = (float)i / GridDivisions;
                    float x = Mathf.Clamp(Chart.xMin + Chart.width * fraction - 24, Chart.xMin, Chart.xMax - 48);
                    Place(TimeAxis[i], x, Chart.yMax + 1, 48, 21);
                    Place(ValueAxis[i], left, Chart.yMax - Chart.height * fraction - 10, AxisWidth - 8, 20);
                }
            }

            internal void Record(int index, float a, float b = Missing, float c = Missing)
            {
                for (int i = 0; i < Readings.Length; ++i)
                {
                    float value = i == 0 ? a : i == 1 ? b : c;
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

        internal void Init(ClientBattle battle, NetworkClock clock, TMP_FontAsset font)
        {
            _battle = battle;
            _clock = clock;
            _font = font;
            raycastTarget = false;
            rectTransform.anchorMin = Vector2.zero;
            rectTransform.anchorMax = Vector2.one;
            rectTransform.pivot = new Vector2(0, 1);
            rectTransform.offsetMin = rectTransform.offsetMax = Vector2.zero;

            _title = Label("BATTLE NETWORK   /   12 s   /   10 Hz", 22, Palette[0]);
            _state = Label("", 19, Color.white, TextAlignmentOptions.Right);
            _frames = Label("", 21, Color.white);
            _inputs = Label("", 19, Muted);
            _stats = Label("", 19, Color.white);
            _plots = new[]
            {
                new Plot(this, "TIMELINES  /  vs Applied", -3, 4, "{0:2}", "Server", "Predict", "Render"),
                new Plot(this, "FRAME GAPS  /  vs Applied", -3, 4, "{0}", "Backlog", "Sim", "Next input"),
                new Plot(this, "NETWORK  /  ms", 0, 50, "{0:2}", "RTT", "Jitter"),
                new Plot(this, "INPUT LEAD  /  frames", 0, 4, "{0:2}", "Extra", "Total target", "Total now"),
                new Plot(this, "INPUT MARGIN  /  frames", -1, 2, "{0}", "P05", "P50", "Required P95"),
                new Plot(this, "SNAPSHOT DELAY  /  frames", 0, 4, "{0:2}", "P50", "P95", "P97"),
                new Plot(this, "RENDER BUFFER  /  frames", 0, 3, "{0:2}", "Available", "EMA", "Target"),
                new Plot(this, "RENDER SPEED  /  x", .95f, 1.05f, "{0:3}", "Scale")
            };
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
            Place(_title, left, 8, summary * .45f, 32);
            Place(_state, left + summary * .45f, 8, summary * .55f, 32);
            Place(_frames, left, 42, summary, 56);
            Place(_inputs, left, 100, summary, 28);
            Place(_stats, (size.x - summary) * .5f, size.y - FooterHeight + 10, summary, 56);

            int columns = size.x >= 1440 ? 2 : 1;
            float width = (size.x - Margin) / columns - Margin;
            float height = (size.y - HeaderHeight - FooterHeight) / (_plots.Length / columns);
            for (int i = 0; i < _plots.Length; ++i)
            {
                _plots[i].Layout(Margin + i % columns * (width + Margin), HeaderHeight + i / columns * height, width, height);
            }
        }

        private static void Place(TMP_Text label, float x, float y, float width, float height)
        {
            label.rectTransform.anchoredPosition = new Vector2(x, -y);
            label.rectTransform.sizeDelta = new Vector2(width, height);
        }

        private TMP_Text Label(string text, int size, Color32 tint, TextAlignmentOptions alignment = TextAlignmentOptions.Left)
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

        private void LateUpdate()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (now >= _nextSample)
            {
                Sample(now);
            }
        }

        private void Sample(double now)
        {
            // 卡顿后只采一次真实状态。保留样本时间，跨长间隔不插值。
            const double interval = 1.0 / SamplesPerSecond;
            _nextSample = now - _nextSample >= interval ? now + interval : _nextSample + interval;
            _times[_next] = now;
            var timeline = _battle.Timeline;
            var prediction = _battle.Prediction;
            var sync = _battle.FrameStateSync;
            var input = _battle.Input;
            var stats = _battle.NetworkStats;
            bool predicting = prediction.IsActive;
            bool timed = timeline.HasServerTime;
            bool hasFrame = sync.LastAppliedServerFrameID != 0;
            bool hasInput = stats.InputSampleCount != 0;
            bool hasDelay = stats.SnapshotSampleCount != 0;
            // 先用 double 相减再转 float，保留落后权威帧的负值和时间轴的小数帧。
            double applied = sync.LastAppliedServerFrameID;
            _plots[0].Record(_next,
                timed && hasFrame ? (float)(timeline.EstimatedServerFrame - applied) : Missing,
                predicting ? (float)(timeline.PredictionFrameID + timeline.PredictionAlpha - applied) : Missing,
                hasFrame ? (float)(timeline.RenderFrameID + timeline.RenderAlpha - applied) : Missing);
            _plots[1].Record(_next, hasFrame ? (float)(sync.LastReceivedServerFrameID - applied) : Missing,
                predicting ? (float)(_battle.CurrentFrameID - applied) : Missing,
                predicting ? (float)(timeline.InputTargetFrameID - applied) : Missing);
            _plots[2].Record(_next, timed ? _clock.RoundTripTime / 1000f : Missing, timed ? _clock.Jitter / 1000f : Missing);
            _plots[3].Record(_next, (float)timeline.TargetInputBufferFrames,
                predicting ? (float)timeline.TargetPredictionLeadFrames : Missing,
                predicting ? (float)timeline.PredictionLeadFrames : Missing);
            _plots[4].Record(_next, hasInput ? (float)stats.InputMarginP05 : Missing, hasInput ? (float)stats.InputMarginP50 : Missing,
                hasInput ? (float)stats.RequiredInputBufferP95 : Missing);
            _plots[5].Record(_next, hasDelay ? (float)stats.SnapshotDelayP50 : Missing, hasDelay ? (float)stats.SnapshotDelayP95 : Missing,
                hasDelay ? (float)stats.SnapshotDelayP97 : Missing);
            _plots[6].Record(_next, hasFrame ? (float)timeline.RenderBufferedFrames : Missing,
                hasFrame ? (float)timeline.SmoothedBufferedFrames : Missing, (float)timeline.TargetRenderBufferFrames);
            _plots[7].Record(_next, timeline.IsRenderReady && !sync.IsStopped ? (float)timeline.RenderTimeScale : Missing);

            string mode = sync.IsStopped ? "STOPPED" : !timed ? "SYNCING" : !hasFrame ? "WAITING" : "LIVE";
            string pred = !prediction.Enabled ? "OFF" : predicting ? "ON" : "WAIT";
            string smooth = _battle.Presentation.Correction.Enabled ? "ON" : "OFF";
            string sizing = timeline.AdaptiveBufferSizingEnabled ? "AUTO" : "FIXED";
            _state.text = $"{mode}  /  Pred {pred}  /  Smooth {smooth}  /  Sizing {sizing}";
            _frames.text = $"Server  {(timed ? ((ulong)timeline.EstimatedServerFrame).ToString() : "--")}"
                + $"<pos=34%>Received  {sync.LastReceivedServerFrameID}<pos=68%>Applied  {sync.LastAppliedServerFrameID}\n"
                + $"Predict  {(predicting ? timeline.PredictionFrameID.ToString() : "--")}"
                + $"<pos=34%>Sim  {(predicting ? _battle.CurrentFrameID.ToString() : "--")}<pos=68%>Render  {timeline.RenderFrameID}";
            _inputs.text = $"Sent  {input.LastSentCommandSeq}<pos=34%>ACK  {sync.LastProcessedCommandSeq}"
                + $"<pos=68%>Pending  {input.PendingCommands.Count}";
            string late = hasInput ? stats.InputLateRate.ToString("P1") : "--";
            _stats.text = $"Input samples  {stats.InputSampleCount}/64<pos=34%>Late inputs  {late}<pos=68%>Snapshot samples  {stats.SnapshotSampleCount}/120\n"
                + $"Underruns  {stats.RenderUnderrunCount}<pos=34%>Wait total  {stats.RenderUnderrunSeconds:F2} s"
                + $"<pos=68%>Catch-up  {(predicting ? _battle.PendingFrames + " f" : "--")}";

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
