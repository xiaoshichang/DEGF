#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Assets.Scripts.DE.Client.Framework;
using System;
using UnityEngine.Scripting;

namespace Assets.Scripts.DE.Client.Network
{
    internal static class NetworkDebugCommands
    {
        private const string NoConnection = "No active KCP connection.";

        private static string Post(Action<NetworkSimulator> command)
        {
            var simulator = NetworkModule.Instance?.Simulator;
            if (simulator == null)
            {
                return NoConnection;
            }
            simulator.Post(command);
            return "Network simulation update queued.";
        }

        [Preserve, GMCommand("Turn simulation on or off. Off releases queued datagrams.", "net.debug.enable")]
        private static string Enable(bool enabled) => Post(sim => sim.SetEnabled(enabled));

        [Preserve, GMCommand("Set extra delay in ms per direction (0-2000).", "net.debug.delay")]
        private static string Delay(int up, int down)
        {
            if (up < 0 || up > 2000 || down < 0 || down > 2000)
            {
                return "Delay must be 0-2000 ms.";
            }
            return Post(sim =>
            {
                sim.Settings.Outgoing.DelayMs = up;
                sim.Settings.Incoming.DelayMs = down;
            });
        }

        [Preserve, GMCommand("Set maximum added jitter in ms per direction (0-1000).", "net.debug.jitter")]
        private static string Jitter(int up, int down)
        {
            if (up < 0 || up > 1000 || down < 0 || down > 1000)
            {
                return "Jitter must be 0-1000 ms.";
            }
            return Post(sim =>
            {
                sim.Settings.Outgoing.JitterMs = up;
                sim.Settings.Incoming.JitterMs = down;
            });
        }

        [Preserve, GMCommand("Set datagram loss in percent per direction (0-100).", "net.debug.loss")]
        private static string Loss(float up, float down)
        {
            if (!(up >= 0 && up <= 100 && down >= 0 && down <= 100))
            {
                return "Loss must be 0-100 percent.";
            }
            return Post(sim =>
            {
                sim.Settings.Outgoing.LossRate = up / 100f;
                sim.Settings.Incoming.LossRate = down / 100f;
            });
        }

        [Preserve, GMCommand("Restart both random sequences.", "net.debug.seed")]
        private static string Seed(int seed) => Post(sim => sim.SetSeed(seed));

        [Preserve, GMCommand("Disable and clear settings, events and counters.", "net.debug.reset")]
        private static string Reset() => Post(sim => sim.Reset());

        [Preserve, GMCommand("Enable a symmetric profile (good, normal, poor, extreme).", "net.debug.profile")]
        private static string Profile(string name)
        {
            NetworkDirectionSettings settings;
            switch (name.ToLowerInvariant())
            {
                case "good":
                    settings = new NetworkDirectionSettings { DelayMs = 10, JitterMs = 5 };
                    break;
                case "normal":
                    settings = new NetworkDirectionSettings { DelayMs = 30, JitterMs = 10, LossRate = .001f };
                    break;
                case "poor":
                    settings = new NetworkDirectionSettings { DelayMs = 60, JitterMs = 30, LossRate = .01f };
                    break;
                case "extreme":
                    settings = new NetworkDirectionSettings { DelayMs = 100, JitterMs = 60, LossRate = .05f };
                    break;
                default:
                    return "Use good, normal, poor or extreme.";
            }
            return Post(sim =>
            {
                sim.Settings.Outgoing = sim.Settings.Incoming = settings;
                sim.SetEnabled(true);
            });
        }

        [Preserve, GMCommand("Drop UDP datagrams for a duration (up, down, both).", "net.debug.blackout")]
        private static string Blackout(string direction, int durationMs) => StartEvent(false, direction, durationMs);

        [Preserve, GMCommand("Hold UDP datagrams for a duration (up, down, both).", "net.debug.hold")]
        private static string Hold(string direction, int durationMs) => StartEvent(true, direction, durationMs);

        private static string StartEvent(bool hold, string direction, int durationMs)
        {
            direction = direction.ToLowerInvariant();
            if (direction != "up" && direction != "down" && direction != "both")
            {
                return "Use up, down or both.";
            }
            if (durationMs <= 0)
            {
                return "Duration must be positive (ms).";
            }
            return Post(sim => sim.StartEvent(hold, direction, durationMs));
        }

        [Preserve, GMCommand("Show applied settings, queued datagrams and losses.", "net.debug.status")]
        private static string Status()
        {
            var simulator = NetworkModule.Instance?.Simulator;
            if (simulator == null)
            {
                return NoConnection;
            }
            var status = simulator.Status;
            var settings = status.Settings;
            var sync = GameInstance.Instance?.GetGameSystem<NetworkTimeSync>();
            return $"Network simulation {(settings.Enabled ? "ON" : "OFF")}  seed {settings.RandomSeed}\n"
                + Describe("UP", settings.Outgoing, status.Outgoing) + "\n"
                + Describe("DOWN", settings.Incoming, status.Incoming)
                + (sync == null ? "" : "\n" + sync.DebugStatus);
        }

        private static string Describe(string name, NetworkDirectionSettings settings, NetworkDirectionStats stats)
        {
            return $"{name}  delay {settings.DelayMs} ms  jitter 0-{settings.JitterMs} ms  loss {settings.LossRate * 100:0.###}%"
                + $"  hold {stats.HoldMs} ms  blackout {stats.BlackoutMs} ms\n"
                + $"Packets {stats.Packets}  random drops {stats.Dropped}  blackout drops {stats.BlackedOut}"
                + $"  queued {stats.Queued} ({stats.QueuedBytes} B)  overflow {stats.Overflow}";
        }
    }
}
#endif
