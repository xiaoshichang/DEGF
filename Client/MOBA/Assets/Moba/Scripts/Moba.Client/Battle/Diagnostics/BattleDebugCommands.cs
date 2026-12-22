#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using UnityEngine.Scripting;

namespace Moba.Client
{
    /// <summary>由 GMModule 扫描注册。属性检查由当前主控玩家发往服务器，其余开关只作用于本机。</summary>
    internal static class BattleDebugCommands
    {
        private const string NoBattle = "No active online battle.";
        private static ClientBattle Current => (GameInstance.Instance as MobaGameInstance)?.CurrentBattle;

        [Preserve, GMCommand("Verify Full and Delta battle properties over the live connection.", "battle.debug.properties")]
        private static string Properties()
        {
            if (Current?.Timeline.IsInitialized != true || GameInstance.Instance is not MobaGameInstance { RoomPlayer: { } player })
            {
                return NoBattle;
            }
            return Current.PropertyCheck.Start(Current, player);
        }

        [Preserve, GMCommand("Tune stick start/release radii, direction threshold and model turn speed.", "battle.debug.movement")]
        private static string Movement(float startRadius, float releaseRadius, float turnDegrees, int degreesPerSecond)
        {
            var battle = Current;
            if (battle?.Timeline.IsInitialized != true)
            {
                return NoBattle;
            }
            if (!(releaseRadius > 0 && releaseRadius < startRadius && startRadius <= BattleGestures.Radius
                && turnDegrees >= 0 && turnDegrees < 180 && degreesPerSecond > 0))
            {
                return $"Expected 0 < release < start <= {BattleGestures.Radius}, 0 <= threshold < 180 and positive turn speed.";
            }
            battle.Input.StickThresholds = (startRadius, releaseRadius, turnDegrees);
            battle.Presentation.TurnSpeedDegreesPerSecond = degreesPerSecond;
            return $"Stick start {startRadius}, release {releaseRadius}, direction threshold {turnDegrees} deg, turn speed {degreesPerSecond} deg/s.";
        }

        [Preserve, GMCommand("Set local movement prediction (on/off).", "battle.debug.prediction")]
        private static string Prediction(bool enabled)
        {
            var battle = Current;
            if (battle?.Timeline.IsInitialized != true)
            {
                return NoBattle;
            }
            battle.Prediction.Enabled = enabled;
            return enabled ? "Prediction requested." : "Prediction disabled.";
        }

        [Preserve, GMCommand("Set local position smoothing (on/off).", "battle.debug.smoothing")]
        private static string Smoothing(bool enabled)
        {
            var battle = Current;
            if (battle?.Timeline.IsInitialized != true)
            {
                return NoBattle;
            }
            battle.Presentation.Heroes.SmoothingEnabled = enabled;
            return enabled ? "Position smoothing enabled." : "Position smoothing disabled.";
        }

        [Preserve, GMCommand("Set adaptive input and render buffer sizing (on/off).", "battle.debug.Adaptive")]
        private static string Adaptive(bool enabled)
        {
            var battle = Current;
            if (battle?.Timeline.IsInitialized != true)
            {
                return NoBattle;
            }
            battle.Timeline.SetAdaptiveBufferSizing(enabled);
            return enabled ? "Adaptive buffer sizing enabled." : "Fixed input and render buffer sizes: 1 frame each.";
        }

        [Preserve, GMCommand("Record local movement (on) or export the trace as CSV (off).", "battle.debug.trace")]
        private static string Trace(bool enabled)
        {
            var battle = Current;
            if (battle?.Timeline.IsInitialized != true)
            {
                return NoBattle;
            }
            return enabled ? battle.MovementTrace.Start() : battle.MovementTrace.Export(battle.BattleId);
        }

        [Preserve, GMCommand("Show or hide the battle network graphs (on/off).", "battle.debug.net")]
        private static string Network(bool enabled)
        {
            if (Current?.Timeline.IsInitialized != true || UIModule.Instance.PeekPanel() is not BattlePanel panel)
            {
                return NoBattle;
            }
            panel.SetNetworkPanel(enabled);
            return enabled ? "Network panel shown." : "Network panel hidden.";
        }
    }
}
#endif
