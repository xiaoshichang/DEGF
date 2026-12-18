#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Assets.Scripts.DE.Client.Network;
using TMPro;
using UnityEngine;
using Assets.Scripts.DE.Client.UI;

namespace Moba.Client
{
    internal sealed class BattleNetworkPanel : NetworkGraphPanel
    {
        internal static bool AnyGraphVisible => Current != null;
        protected override float HeaderHeight => 170;
        protected override float FooterHeight => 94;
        private TMP_Text _traffic;
        private ClientBattle _battle;
        private NetworkTimeSync _timeSync;
        private TMP_Text _title;
        private TMP_Text _state;
        private TMP_Text _frames;
        private TMP_Text _inputs;
        private TMP_Text _simulation;
        private TMP_Text _stats;
        internal void Init(ClientBattle battle, NetworkTimeSync timeSync, TMP_FontAsset font)
        {
            _battle = battle;
            _timeSync = timeSync;
            InitializeGraph(font);
        }

        protected override Plot[] CreatePlots()
        {
            _traffic = Label("", 18, Muted);
            _title = Label("BATTLE NETWORK   /   12 s   /   10 Hz", 22, Palette[0]);
            _state = Label("", 19, Color.white, TextAlignmentOptions.Right);
            _frames = Label("", 21, Color.white);
            _inputs = Label("", 19, Muted);
            _simulation = Label("", 18, Palette[1]);
            _stats = Label("", 19, Color.white);
            return new[]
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
        }

        protected override void LayoutLabels(float left, float summary, Vector2 size)
        {
            Place(_traffic, left, 137, summary, 26);
            Place(_title, left, 5, summary * .45f, 29);
            Place(_state, left + summary * .45f, 5, summary * .55f, 29);
            Place(_frames, left, 34, summary, 51);
            Place(_inputs, left, 85, summary, 26);
            Place(_simulation, left, 111, summary, 26);
            Place(_stats, (size.x - summary) * .5f, size.y - FooterHeight + 5, summary, 84);

        }

        private static string Direction(string name, NetworkDirectionSettings settings, NetworkDirectionStats stats)
        {
            string active = stats.BlackoutMs > 0 ? $"  BLACKOUT {stats.BlackoutMs}ms"
                : stats.HoldMs > 0 ? $"  HOLD {stats.HoldMs}ms" : "";
            return $"{name} {settings.DelayMs}ms +0-{settings.JitterMs}ms {settings.LossRate * 100:0.###}%{active}";
        }

        protected override void Record(Plot[] plots, int index)
        {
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
            plots[0].Record(index,
                timed && hasFrame ? (float)(timeline.EstimatedServerFrame - applied) : Missing,
                predicting ? (float)(timeline.PredictionFrameID + timeline.PredictionAlpha - applied) : Missing,
                hasFrame ? (float)(timeline.RenderFrameID + timeline.RenderAlpha - applied) : Missing);
            plots[1].Record(index, hasFrame ? (float)(sync.LastReceivedServerFrameID - applied) : Missing,
                predicting ? (float)(_battle.CurrentFrameID - applied) : Missing,
                predicting ? (float)(timeline.InputTargetFrameID - applied) : Missing);
            var clock = _timeSync.Clock;
            plots[2].Record(index, timed ? clock.RoundTripTime / 1000f : Missing, timed ? clock.Jitter / 1000f : Missing);
            plots[3].Record(index, (float)timeline.TargetInputBufferFrames,
                predicting ? (float)timeline.TargetPredictionLeadFrames : Missing,
                predicting ? (float)timeline.PredictionLeadFrames : Missing);
            plots[4].Record(index, hasInput ? (float)stats.InputMarginP05 : Missing, hasInput ? (float)stats.InputMarginP50 : Missing,
                hasInput ? (float)stats.RequiredInputBufferP95 : Missing);
            plots[5].Record(index, hasDelay ? (float)stats.SnapshotDelayP50 : Missing, hasDelay ? (float)stats.SnapshotDelayP95 : Missing,
                hasDelay ? (float)stats.SnapshotDelayP97 : Missing);
            plots[6].Record(index, hasFrame ? (float)timeline.RenderBufferedFrames : Missing,
                hasFrame ? (float)timeline.SmoothedBufferedFrames : Missing, (float)timeline.TargetRenderBufferFrames);
            plots[7].Record(index, timeline.IsRenderReady && !sync.IsStopped ? (float)timeline.RenderTimeScale : Missing);

            string mode = sync.IsStopped ? "STOPPED" : !timed ? "SYNCING" : !hasFrame ? "WAITING" : "LIVE";
            string pred = !prediction.Enabled ? "OFF" : predicting ? "ON" : "WAIT";
            string smooth = _battle.Presentation.Correction.Enabled ? "ON" : "OFF";
            string sizing = timeline.AdaptiveBufferSizingEnabled ? "AUTO" : "FIXED";
            var sim = NetworkModule.Instance.SimulationStatus;
            _simulation.text = sim.Settings.Enabled
                ? "SIMULATION    " + Direction("UP", sim.Settings.Outgoing, sim.Outgoing)
                    + "    /    " + Direction("DOWN", sim.Settings.Incoming, sim.Incoming)
                : "";
            var trace = _battle.MovementTrace;
            _title.text = !timed ? _timeSync.DebugSequences
                : trace.Recording ? "BATTLE NETWORK   /   TRACE REC" : "BATTLE NETWORK   /   12 s   /   10 Hz";
            _state.text = $"{mode}  /  Pred {pred}  /  Smooth {smooth}  /  Sizing {sizing}";
            _frames.text = $"Server  {(timed ? ((ulong)timeline.EstimatedServerFrame).ToString() : "--")}"
                + $"<pos=34%>Received  {sync.LastReceivedServerFrameID}<pos=68%>Applied  {sync.LastAppliedServerFrameID}\n"
                + $"Predict  {(predicting ? timeline.PredictionFrameID.ToString() : "--")}"
                + $"<pos=34%>Sim  {(predicting ? _battle.CurrentFrameID.ToString() : "--")}<pos=68%>Render  {timeline.RenderFrameID}";
            _inputs.text = $"Sent  {input.LastSentCommandSeq}<pos=25%>ACK  {sync.LastProcessedCommandSeq}"
                + $"<pos=50%>Pending  {input.PendingCommands.Count}<pos=75%>Click  {input.LastMoveClick}";
            string late = hasInput ? stats.InputLateRate.ToString("P1") : "--";
            _stats.text = $"Input samples  {stats.InputSampleCount}/64<pos=34%>Late inputs  {late}<pos=68%>Snapshot samples  {stats.SnapshotSampleCount}/120\n"
                + $"Underruns  {stats.RenderUnderrunCount}<pos=34%>Wait total  {stats.RenderUnderrunSeconds:F2} s"
                + $"<pos=68%>Catch-up  {(predicting ? _battle.PendingFrames + " f" : "--")}\n"
                + $"Last replay  {(predicting ? trace.LastReplay + " f" : "--")}<pos=34%>Corrections  {trace.Corrections}"
                + $"<pos=68%>Last / peak  {trace.LastDistance:F3} / {trace.PeakDistance:F3} m";

            var traffic = _battle.Traffic;
            var up = traffic.Inputs.Value;
            var down = traffic.Snapshots.Value;
            _traffic.text = up.Ready
                ? $"Input  {up.PerSecond:F1}/s  {up.BytesPerSecond:F0} B/s    Snapshot  {down.PerSecond:F1}/s  {down.BytesPerSecond / 1024:F2} KiB/s"
                    + $"    Avg / max  {down.AverageBytes:F0} / {down.MaxBytes} B    Full / delta  {traffic.Full} / {traffic.Delta}"
                : "Battle traffic  --";
        }
    }
}
#endif
