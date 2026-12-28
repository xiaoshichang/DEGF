#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using UnityEngine.Scripting;

namespace Moba.Client
{
    /// <summary>由 GMModule 扫描注册。属性检查和修改发往服务器，表现开关只作用于本机。</summary>
    internal static partial class BattleDebugCommands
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

        [Preserve, GMCommand("Add a modifier and return its handle (e.g. MaxHealth AddBase 500).", "battle.attr.add")]
        private static string Add(string attribute, string operation, string magnitude)
            => SendAttributeCommand("add", 0, "", attribute, operation, magnitude);

        [Preserve, GMCommand("Replace a GM modifier (e.g. 1 MaxHealth AddBase 800).", "battle.attr.update")]
        private static string Update(string handle, string attribute, string operation, string magnitude)
            => SendAttributeCommand("update", 0, handle, attribute, operation, magnitude);

        [Preserve, GMCommand("Remove a GM modifier by its handle.", "battle.attr.remove")]
        private static string Remove(string handle) => SendAttributeCommand("remove", 0, handle);

        [Preserve, GMCommand("List current attributes and active modifiers.", "battle.attr.list")]
        private static string ListAttributes() => SendAttributeCommand("list", 0);

        [Preserve, GMCommand("Lose health directly, bypassing mitigation and shields.", "battle.resource.damage")]
        private static string Damage(int amount) => SendAttributeCommand("damage", amount);

        [Preserve, GMCommand("Heal by an amount before healing modifiers.", "battle.resource.heal")]
        private static string Heal(int amount) => SendAttributeCommand("heal", amount);

        [Preserve, GMCommand("Spend mana if sufficient.", "battle.resource.spendMana")]
        private static string SpendMana(int amount) => SendAttributeCommand("spendMana", amount);

        [Preserve, GMCommand("Restore mana up to the maximum.", "battle.resource.restoreMana")]
        private static string RestoreMana(int amount) => SendAttributeCommand("restoreMana", amount);

        [Preserve, GMCommand("Damage target by ID, type, amount, optional penetration and comma-separated damage tags.", "battle.damage")]
        private static string ApplyDamage(int target, string type, string amount, int penetration = 0, string tags = "")
            => Settlement(target, "ApplyDamage", type, amount, penetration.ToString(), tags);

        [Preserve, GMCommand("Heal target by ID and raw amount.", "battle.heal")]
        private static string ApplyHeal(int target, string amount) => Settlement(target, "ApplyHeal", value: amount);

        [Preserve, GMCommand("Add Physical, Magical or Universal shield for a duration in seconds.", "battle.shield.add")]
        private static string Shield(int target, string type, int amount, string duration)
            => Settlement(target, "AddShield", type, amount.ToString(), duration);

        [Preserve, GMCommand("Remove a shield by target ID and local handle.", "battle.shield.remove")]
        private static string RemoveShield(int target, string handle) => Settlement(target, "RemoveShield", value: handle);

        [Preserve, GMCommand("Show active buffs, sources, strength and expiry.", "battle.buff.list")]
        private static string Buffs(int target) => Settlement(target, "Buffs");

        [Preserve, GMCommand("Show active shields on the target.", "battle.shield.list")]
        private static string Shields(int target) => Settlement(target, "Shields");

        [Preserve, GMCommand("Add State.DamageImmune or State.Block with seconds and optional damage tag filters.", "battle.defense.add")]
        private static string Defense(int target, string type, string duration, string tags = "")
            => Settlement(target, "AddDefense", type, extra: duration, tags: tags);

        [Preserve, GMCommand("Show life, respawn and the last settlement.", "battle.life.show")]
        private static string Life(int target) => Settlement(target, "Life");

        [Preserve, GMCommand("Kill target directly.", "battle.life.kill")]
        private static string Kill(int target) => Settlement(target, "Kill");

        [Preserve, GMCommand("Respawn dead target immediately.", "battle.life.respawn")]
        private static string Respawn(int target) => Settlement(target, "Respawn");

        private static string Settlement(int target, string op, string type = "", string value = "", string extra = "", string tags = "")
        {
            var battle = Current;
            if (battle?.Timeline.IsInitialized != true || battle.FrameStateSync.IsStopped || !battle.Players.TryGetLocalEntityId(out _)
                || GameInstance.Instance is not MobaGameInstance { RoomPlayer: { } player })
            {
                return NoBattle;
            }
            return player.CallServer("RequestBattleSettlement", battle.BattleId, target, op, type, value, extra, tags)
                ? $"Sent {op} to the battle server." : "Failed to send settlement.";
        }

        private static string SendAttributeCommand(string command, int amount, string handle = "", string attribute = "",
            string operation = "", string magnitude = "")
        {
            var battle = Current;
            if (battle?.Timeline.IsInitialized != true || battle.FrameStateSync.IsStopped || !battle.Players.TryGetLocalEntityId(out _)
                || GameInstance.Instance is not MobaGameInstance { RoomPlayer: { } player })
            {
                return NoBattle;
            }

            return player.CallServer("RequestBattleAttributeCommand", battle.BattleId, command, amount, handle, attribute, operation, magnitude)
                ? $"Sent {command} to the battle server." : "Failed to send attribute command.";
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
            battle.Presentation.Entities.HeroPoses.SmoothingEnabled = enabled;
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
