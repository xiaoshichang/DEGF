#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Scripting;

namespace Assets.Scripts.DE.Client.Network
{
    /// <summary>只在页面可见时查询本连接的 Gate 统计，两个 Demo 使用同一个入口。</summary>
    internal sealed class NetworkLinkPanel : NetworkGraphPanel
    {
        private const float WindowWarningRatio = 0.8f;
        private const uint QueueWarningMs = 1000;
        private static readonly Color32 BacklogColor = new Color32(255, 104, 104, 255);
        private TMP_Text _title, _status, _traffic, _client, _gate;
        private NetworkStatsQuery _query;

        [Preserve, GMCommand("Show or hide the network link graphs (on/off).", "net.debug.stats")]
        private static string ShowStats(bool enabled)
        {
            if (!enabled)
            {
                CloseCurrent();
                return "Network link panel hidden.";
            }
            if (!NetworkModule.Instance.IsConnected || !AuthModule.Instance.IsAuthenticated)
                return "Sign in before opening network statistics.";
            if (Current is not NetworkLinkPanel)
            {
                var panel = Open<NetworkLinkPanel>();
                panel._query = NetworkModule.Instance.StatsQuery;
                panel._query.Reset();
                panel.InitializeGraph(TMP_Settings.defaultFontAsset);
            }
            return "Network link panel shown.";
        }

        internal static void CloseCurrent()
        {
            if (Current is NetworkLinkPanel panel) panel.Close();
        }

        protected override Plot[] CreatePlots()
        {
            _title = Label("NETWORK LINK    /    12 s    /    10 Hz", 22, Palette[0]);
            _status = Label("", 19, Color.white, TextAlignmentOptions.Right);
            _traffic = Label("", 18, Muted);
            _client = Label("", 18, Muted);
            _gate = Label("", 18, Muted);
            return new[]
            {
                new Plot(this, "RTT  /  ms", 0, 50, "{0:1}", "App", "Client", "Gate"),
                new Plot(this, "KCP TIMERS  /  ms", 0, 100, "{0}", "C Var", "G Var", "C RTO", "G RTO"),
                new Plot(this, "UDP  /  KiB/s", 0, 4, "{0:2}", "Up", "Down", "Gate TX", "Gate RX"),
                new Plot(this, "UDP  /  packets/s", 0, 40, "{0:1}", "Up", "Down", "Gate TX", "Gate RX"),
                CreateSendPlot("CLIENT SEND  /  seg"),
                CreateSendPlot("GATE SEND  /  seg"),
                new Plot(this, "RETRANSMIT  /  %", 0, 5, "{0:2}", "Client", "Gate"),
                new Plot(this, "QUEUE DELAY  /  ms", 0, 20, "{0}", "Client", "Gate", "Dispatch TX", "Dispatch RX")
            };
        }

        private Plot CreateSendPlot(string title)
        {
            return new Plot(this, title, 0, 4, "{0}", "Queue", "Flight")
            {
                IntegerGrid = true,
                ExtraReading = Label("Limit  --", 19, Muted, TextAlignmentOptions.Right)
            };
        }

        private static void RecordSend(Plot plot, int index, in KcpStatistics kcp, bool live)
        {
            uint queue = kcp.Queues.SendQueue;
            uint flight = kcp.Queues.SendBuffer;
            uint limit = kcp.EffectiveSendWindow;
            plot.Record(index, live ? queue : Missing, live ? flight : Missing);
            // 用队首实际等待时间判定积压，避免把同一份 Gate 快照重复显示的时间算进去。
            bool delayed = live && queue > 0 && kcp.SendQueueAgeMs >= QueueWarningMs;
            plot.Readings[0].color = delayed ? BacklogColor : Palette[0];
            bool constrained = live && (limit == 0 || flight >= limit * WindowWarningRatio);
            plot.ExtraReading.color = constrained ? Palette[1] : Muted;
            if (live)
                plot.ExtraReading.SetText("Limit  {0}", limit);
            else
                plot.ExtraReading.text = "Limit  --";
        }

        protected override void LayoutLabels(float left, float summary, Vector2 size)
        {
            Place(_title, left, 5, summary * .42f, 29);
            Place(_status, left + summary * .42f, 5, summary * .58f, 29);
            Place(_traffic, left, 34, summary, 105);
            float half = (size.x - 60) * .5f;
            Place(_client, 24, size.y - FooterHeight, half, FooterHeight - 6);
            Place(_gate, 36 + half, size.y - FooterHeight, half, FooterHeight - 6);
        }

        private static string Flow(string name, NetworkTrafficStatistics udp, NetworkTrafficStatistics msg)
        {
            string packet = udp.Ready ? $"{udp.AverageBytes:F0} / {udp.MaxBytes} B" : "--";
            string frames = msg.Ready ? $"{msg.PerSecond:F1}/s   {msg.BytesPerSecond / 1024:F2} KiB/s   avg / max {msg.AverageBytes:F0} / {msg.MaxBytes} B" : "--";
            return $"{name}<pos=14%>UDP avg / max {packet}<pos=40%>{udp.TotalBytes / 1024:F1} KiB total<pos=58%>CS   {frames}";
        }

        private static string Peer(string name, KcpStatistics k)
        {
            string cwnd = k.CongestionControlEnabled ? k.CongestionWindow.ToString() : "OFF";
            var q = k.Queues;
            var p = k.Peaks;
            return $"{name}     Wnd  send {k.SendWindow}   recv {k.ReceiveWindow}   remote {k.RemoteWindow}   cwnd {cwnd}\n"
                + $"TX   pending {q.WaitSend}    peak queue / flight {p.SendQueue} / {p.SendBuffer}\n"
                + $"RX   buffer / ready {q.ReceiveBuffer} / {q.ReceiveQueue}    peak {p.ReceiveBuffer} / {p.ReceiveQueue}\n"
                + $"PUSH   first {k.OriginalSegments}    fast {k.FastRetransmits}    timeout {k.TimeoutRetransmits}";
        }

        protected override void Record(Plot[] plots, int index)
        {
            if (!AuthModule.Instance.IsAuthenticated)
            {
                Close();
                return;
            }

            _query.Poll();
            var module = NetworkModule.Instance;
            var client = module.LocalStatistics;
            var gate = module.RemoteStatistics;
            bool received = _query.Sequence != 0;
            bool live = module.HasFreshRemoteStatistics;
            var c = client.Kcp;
            var g = gate.Kcp;
            var clock = GameInstance.Instance.GetGameSystem<NetworkTimeSync>()?.Clock;
            _status.color = live ? Palette[0] : Palette[1];
            _status.text = received
                ? $"GATE  {(live ? "LIVE" : "STALE")}    Seq {_query.Sequence}    Stats RTT {_query.RttMs} ms    Age {_query.AgeMs} ms"
                : _query.Stale ? "GATE  NO REPLY    /    LOCAL DATA ONLY" : "GATE  WAITING    /    LOCAL DATA ONLY";
            _traffic.text = Flow("Client TX", client.UdpSent, client.MessagesSent) + "\n"
                + Flow("Client RX", client.UdpReceived, client.MessagesReceived) + "\n"
                + (live ? Flow("Gate TX", gate.UdpSent, gate.MessagesSent) + "\n"
                    + Flow("Gate RX", gate.UdpReceived, gate.MessagesReceived) : "Gate TX / RX    --");
            _client.text = Peer("CLIENT", c) + $"\nDispatch   TX {client.PendingSendMessages} messages    RX {client.PendingReceiveChunks} chunks";
            _gate.text = live ? Peer("GATE", g) + "\nGate sampled on request    /    ~1 Hz"
                : received ? "GATE    STALE    /    Remote curves paused" : "GATE    Waiting for first sample";

            plots[0].Record(index, clock?.IsSynchronized == true ? clock.RoundTripTime / 1000f : Missing,
                c.SmoothedRttMs > 0 ? c.SmoothedRttMs : Missing, live && g.SmoothedRttMs > 0 ? g.SmoothedRttMs : Missing);
            plots[1].Record(index, c.SmoothedRttMs > 0 ? c.RttVariationMs : Missing,
                live && g.SmoothedRttMs > 0 ? g.RttVariationMs : Missing, c.RtoMs, live ? g.RtoMs : Missing);
            bool localRates = client.UdpSent.Ready;
            bool remoteRates = live && gate.UdpSent.Ready;
            plots[2].Record(index, localRates ? client.UdpSent.BytesPerSecond / 1024 : Missing,
                localRates ? client.UdpReceived.BytesPerSecond / 1024 : Missing,
                remoteRates ? gate.UdpSent.BytesPerSecond / 1024 : Missing, remoteRates ? gate.UdpReceived.BytesPerSecond / 1024 : Missing);
            plots[3].Record(index, localRates ? client.UdpSent.PerSecond : Missing, localRates ? client.UdpReceived.PerSecond : Missing,
                remoteRates ? gate.UdpSent.PerSecond : Missing, remoteRates ? gate.UdpReceived.PerSecond : Missing);
            RecordSend(plots[4], index, c, c.SendWindow > 0);
            RecordSend(plots[5], index, g, live);
            plots[6].Record(index, c.RetransmitPercent, live ? g.RetransmitPercent : Missing);
            plots[7].Record(index, c.SendQueueAgeMs, live ? g.SendQueueAgeMs : Missing, client.SendDispatchDelayMs, client.ReceiveDispatchDelayMs);
        }
    }
}
#endif
