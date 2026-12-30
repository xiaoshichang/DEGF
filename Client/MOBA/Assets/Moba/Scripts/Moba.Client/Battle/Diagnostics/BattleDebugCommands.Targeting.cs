#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Globalization;
using Assets.Scripts.DE.Client.Framework;
using FixedNumerics;
using Moba.Battle;
using UnityEngine.Scripting;

namespace Moba.Client
{
    internal static partial class BattleDebugCommands
    {
        [Preserve, GMCommand("Show local ability input and the latest submitted ability command.", "battle.debug.ability")]
        private static string ShowAbilityInput()
        {
            var battle = Current;
            if (battle?.Controls?.Abilities is not { } abilities)
            {
                return NoBattle;
            }
            var state = abilities.State;
            var attack = battle.Prediction.Attack;
            return $"Phase={state.Phase} Slot={state.Slot} Mode={state.InputMode} BeginSeq={state.BeginCommandSeq} " +
                $"First={state.FirstTarget.Value} Preview={state.PreviewTarget.Kind} Pending={battle.Input.PendingCommands.Count} " +
                $"AttackSeq={attack?.Current.CommandSeq ?? 0} Target={attack?.Current.Target.EntityId.Value ?? 0} " +
                $"Paused={attack?.IsPaused ?? false} ConfirmedAction={attack?.ConfirmedActionSequence ?? 0} " +
                battle.Input.AbilityDiagnostics;
        }

        [Preserve, GMCommand("Show the authoritative ability, target, movement control and chase path.", "battle.target.show")]
        private static string ShowTarget() => InspectTargets("show");

        [Preserve, GMCommand("List nearby enemies in basic attack acquisition order.", "battle.target.list")]
        private static string ListTargets() => InspectTargets("list");

        private static string InspectTargets(string command)
        {
            var battle = Current;
            if (battle?.Timeline.IsInitialized != true || battle.FrameStateSync.IsStopped || !battle.Players.TryGetLocalEntityId(out _)
                || GameInstance.Instance is not MobaGameInstance { RoomPlayer: { } player })
            {
                return NoBattle;
            }
            return player.CallServer("RequestBattleTargets", battle.BattleId, command) ? "Requested targets." : "Failed to request targets.";
        }

        [Preserve, GMCommand("Attack a specific entity or acquire a target automatically.", "battle.target.attack")]
        private static string Attack(string entity = null) => CastAtUnit(AbilitySlot.BasicAttack, entity);

        [Preserve, GMCommand("Submit an instant skill (slot 1-3, optional entity ID).", "battle.target.cast")]
        private static string Cast(int slot, string entity = null) => CastAtUnit((AbilitySlot)slot, entity);

        private static string CastAtUnit(AbilitySlot slot, string entity)
        {
            if (entity == null)
            {
                return SendTarget(BattleCommand.CastAbility(slot));
            }
            if (!uint.TryParse(entity, NumberStyles.None, CultureInfo.InvariantCulture, out uint id) || id == 0)
            {
                return "Expected a positive battle entity ID.";
            }
            return SendTarget(BattleCommand.CastAbility(slot, BattleTarget.FromEntity(new BattleEntityId(id))));
        }

        [Preserve, GMCommand("Select two different enemy IDs.", "battle.target.pair")]
        private static string Pair(int slot, long first, long second)
        {
            if (first <= 0 || second <= 0 || first > uint.MaxValue || second > uint.MaxValue || first == second)
            {
                return "Expected two different positive battle entity IDs.";
            }
            var target = BattleTarget.FromEntityPair(new BattleEntityId((uint)first), new BattleEntityId((uint)second));
            return SendTarget(BattleCommand.CastAbility((AbilitySlot)slot, target));
        }

        [Preserve, GMCommand("Submit a world point, or release a charge with its begin sequence.", "battle.target.point")]
        private static string Point(int slot, decimal x, decimal y, long beginSeq = 0) => VectorCommand(slot, x, y, false, beginSeq);

        [Preserve, GMCommand("Submit a direction, begin a hold or release a directional charge.", "battle.target.direction")]
        private static string Direction(int slot, decimal x, decimal y, long beginSeq = 0) => VectorCommand(slot, x, y, true, beginSeq);

        private static string VectorCommand(int slot, decimal x, decimal y, bool direction, long beginSeq)
        {
            static bool Valid(decimal value) => value >= int.MinValue / 10000m && value <= int.MaxValue / 10000m
                && decimal.Round(value, 4) == value;
            if (!Valid(x) || !Valid(y) || beginSeq < 0 || beginSeq > uint.MaxValue)
            {
                return "Invalid vector or begin sequence. Coordinates support up to four decimal places.";
            }
            var vector = new FixedVector2((FixedPoint)x, (FixedPoint)y);
            if (direction && vector == FixedVector2.Zero)
            {
                return "Direction must be nonzero.";
            }
            var target = direction ? BattleTarget.FromDirection(vector) : BattleTarget.FromPoint(vector);
            var abilitySlot = (AbilitySlot)slot;
            if (beginSeq != 0)
            {
                return SendTarget(BattleCommand.ReleaseAbility(abilitySlot, (uint)beginSeq, target));
            }

            var battle = Current;
            if (direction && slot >= 1 && slot <= 3 && battle?.Timeline.IsInitialized == true
                && battle.Players.TryGetLocalEntityId(out var id)
                && battle.Battle.GetSystem<BattleEntitySystem>().TryGetEntity(id, out var entity)
                && entity is BattleHero hero && hero.Abilities[abilitySlot].Ability.InputTrigger == AbilityInputTrigger.Hold)
            {
                return SendTarget(BattleCommand.BeginAbility(abilitySlot, target));
            }
            return SendTarget(BattleCommand.CastAbility(abilitySlot, target));
        }

        [Preserve, GMCommand("Begin charging. Use the returned sequence to release or cancel.", "battle.target.begin")]
        private static string Begin(int slot) => SendTarget(BattleCommand.BeginAbility((AbilitySlot)slot));

        [Preserve, GMCommand("Release a held direction skill.", "battle.target.release")]
        private static string Release(int slot, long beginSeq) => EndAbility(slot, beginSeq, false);

        [Preserve, GMCommand("Cancel a hold or charge.", "battle.target.cancel")]
        private static string Cancel(int slot, long beginSeq) => EndAbility(slot, beginSeq, true);

        private static string EndAbility(int slot, long beginSeq, bool cancel)
        {
            if (beginSeq <= 0 || beginSeq > uint.MaxValue)
            {
                return "Expected a positive begin sequence.";
            }
            return SendTarget(cancel ? BattleCommand.CancelAbility((AbilitySlot)slot, (uint)beginSeq)
                : BattleCommand.ReleaseAbility((AbilitySlot)slot, (uint)beginSeq));
        }

        private static string SendTarget(in BattleCommand command)
        {
            var battle = Current;
            if (battle?.Timeline.IsInitialized != true || battle.FrameStateSync.IsStopped)
            {
                return NoBattle;
            }
            if (command.Slot < AbilitySlot.BasicAttack || command.Slot > AbilitySlot.Skill3)
            {
                return "Expected slot 0 (attack) or 1-3 (skill).";
            }
            var request = command;
            if (battle.Controls?.Abilities is { } abilities)
            {
                var grant = abilities.Hero.Abilities[command.Slot].OverrideBuffInstanceId;
                request = command.Type switch
                {
                    BattleCommandType.CastAbility => BattleCommand.CastAbility(command.Slot, command.Target, grant),
                    BattleCommandType.BeginAbility => BattleCommand.BeginAbility(command.Slot, command.Target, grant),
                    _ => command
                };
            }
            return battle.Input.SendCommand(request, out uint sequence)
                ? $"Submitted {command.Type} Slot={command.Slot} CommandSeq={sequence}."
                : "Invalid target parameters, stale begin sequence or input queue unavailable.";
        }
    }
}
#endif
