using System.Text.Json;
using FixedNumerics;

namespace Moba.Battle.Simulation;

internal sealed partial class ContractRun
{
    private ScenarioHero? external;
    private object? Scene(JsonElement d)
    {
        decimal At() => d.GetProperty("at").GetDecimal();
        switch (d.Text("action"))
        {
            case "reset":
                external = actors[d.Int("keep")];
                Init(d.GetProperty("initial"));
                break;
            case "foreignAttack": scenario.At(At()).Attack(actors[d.Int("actor")], external!); break;
            case "hero": AddHero(d); break;
            case "frame": return BattleSimulationRunner.FrameAt(At());
            case "time": scenario.At(At()); break;
            case "clock": run.Runner.RunUntil(At()); return run.Runner.CurrentFrameID;
            case "inspect":
                return new { frame = run.Runner.CurrentFrameID, seats = run.Init.Heroes.Count,
                    owners = run.Init.Heroes.All(x => Enum.GetValues<AbilitySlot>().All(slot =>
                        Hero(Battle, x.Seat.SeatId).Abilities[slot].OwnerId == x.EntityId)) };
            case "watch":
                var actor = actors[d.Int("actor")];
                var check = At() == 0 ? scenario.CheckInitial() : d.Flag("eventually")
                    ? scenario.Eventually(At(), d.GetProperty("until").GetDecimal())
                    : scenario.Throughout(At(), d.GetProperty("until").GetDecimal());
                if (d.TryGetProperty("mana", out var mana))
                {
                    check.Equal(actor, h => h.State.Mana, mana.GetInt32());
                }
                else
                {
                    check.Equal(actor, h => h.Control, d.EnumValue<BattleMovementControl>("control"));
                }
                break;
            default: throw new InvalidDataException($"Unknown scene action {d}.");
        }
        return null;
    }

    private object CommandOperation(JsonElement d)
    {
        uint sequence = d.GetProperty("sequence").GetUInt32();
        ulong frame = d.GetProperty("frame").GetUInt64();
        if (d.Text("action") == "inject")
        {
            var hero = Hero(Battle, d.Int("actor", 1));
            var before = hero.Intent.AbilityIntent;
            var payload = d.GetProperty("payload").EnumerateArray().Select(x => x.GetByte()).ToArray();
            if (!BattleInputCodec.TryEncode(sequence, frame, (byte)d.EnumValue<BattleCommandType>("type"), payload, out _, out var raw))
            {
                throw new InvalidDataException("Payload cannot be encoded.");
            }
            var result = Battle.GetSystem<BattleIntentSystem>().ProcessInput(hero.Id, raw);
            return new { result = result.ToString(), unchanged = Equals(before, hero.Intent.AbilityIntent) };
        }
        if (d.Text("action") != "codec")
        {
            throw new InvalidDataException($"Unknown command action {d}.");
        }
        var command = Command(d.GetProperty("command"));
        if (!BattleCommandCodec.TryEncode(sequence, frame, command, out var message, out _))
        {
            return new { encoded = false };
        }
        if (!BattleInputCodec.TryDecode(message, out var input))
        {
            return new { encoded = true, decoded = false };
        }
        var status = BattleCommandCodec.Decode(input, out var decoded);
        return new { encoded = true, decoded = true, sequence = input.CommandSeq, frame = input.TargetFrameID,
            result = status.ToString(), equal = command.Equals(decoded) };
    }

    private object? TargetOperation(JsonElement d, BattleHero hero)
    {
        var targets = Battle.GetSystem<BattleTargetingSystem>();
        if (d.Text("action") == "find")
        {
            var query = new BattleTargetQuery(hero.Id, BattleCaseRunner.Vector(d.GetProperty("center")),
                (FixedPoint)d.GetProperty("radius").GetDecimal(), d.EnumValue<BattleTargetRelation>("relation"), d.Flag("includeSelf"));
            return targets.TryFindTarget(query, out var id) ? id.Value : null;
        }
        var spec = hero.Abilities[d.EnumValue<AbilitySlot>("slot")];
        var target = BattleCaseRunner.Target(d.GetProperty("target"));
        var result = d.Text("action") switch
        {
            "first" => targets.ValidateFirstEnemy(hero, spec, target.EntityId),
            "resolve" => targets.ResolveTarget(hero, spec, target),
            _ => throw new InvalidDataException($"Unknown target action {d}.")
        };
        return new { status = result.Status.ToString(), failure = result.Failure.ToString() };
    }
}
