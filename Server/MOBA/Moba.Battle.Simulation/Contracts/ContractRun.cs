using System.Text.Json;
using FixedNumerics;

namespace Moba.Battle.Simulation;

internal static class InputFields
{
    internal static JsonElement Field(this JsonElement data, string key) =>
        data.TryGetProperty(key, out var value) ? value : default;
    internal static string Text(this JsonElement data, string key) => data.GetProperty(key).GetString()!;
    internal static int Int(this JsonElement data, string key, int fallback = 0) =>
        data.TryGetProperty(key, out var value) ? value.GetInt32() : fallback;
    internal static bool Flag(this JsonElement data, string key) => data.TryGetProperty(key, out var v) && v.GetBoolean();
    internal static T EnumValue<T>(this JsonElement data, string key) where T : struct =>
        Enum.TryParse<T>(data.Text(key), out var value) ? value : throw new InvalidDataException($"Invalid {key}: {data}");
}

/// <summary>按 JSON 顺序驱动公开接口。每行参数独享场景、资源和观测结果。</summary>
internal sealed partial class ContractRun(BattleAssets assets) : IDisposable
{
    private readonly Dictionary<string, JsonElement> checks = new();
    private readonly List<IDisposable> owned = new();
    private readonly Dictionary<string, ScenarioRun> runs = new();
    private readonly Dictionary<int, ScenarioHero> actors = new();
    private readonly List<ScenarioModifier> sources = new();
    private BattleScenario scenario = null!;
    private ScenarioRun run = null!;
    private BattleInstance Battle => simulation?.Battle ?? run.Runner.Battle;
    private static BattleHero Hero(BattleInstance battle, int seat) =>
        (BattleHero)battle.GetSystem<BattleEntitySystem>().Entities[seat - 1];

    private T Own<T>(T item) where T : IDisposable
    {
        owned.Add(item);
        return item;
    }

    public void Dispose()
    {
        for (int i = owned.Count - 1; i >= 0; --i)
        {
            owned[i].Dispose();
        }
        bytes.Dispose();
    }

    internal static int Execute(string path, JsonElement root, BattleAssets assets, int selected)
    {
#if !DEBUG
        if (root.Flag("debugOnly"))
        {
            throw new InvalidDataException("Requires a Debug build.");
        }
#endif
        var rows = root.TryGetProperty("rows", out var table) ? table.EnumerateArray().ToArray() : [root];
        if (rows.Length == 0 || selected < 0 || selected > rows.Length)
        {
            throw new InvalidDataException("Invalid row.");
        }
        for (int i = 0; i < rows.Length; ++i)
        {
            if (selected != 0 && selected != i + 1)
            {
                continue;
            }
            using var driver = new ContractRun(assets);
            driver.Apply($"{path} row={i + 1}", root.GetProperty("initial"), rows[i]);
        }
        return selected > 0 ? 1 : rows.Length;
    }

    private void Apply(string name, JsonElement initial, JsonElement row)
    {
        foreach (var p in row.GetProperty("checks").EnumerateObject())
        {
            checks.Add(p.Name, p.Value);
        }
        if (checks.Count == 0)
        {
            throw new InvalidDataException($"{name}: empty checks.");
        }
        Init(initial);
        foreach (var input in row.GetProperty("inputs").EnumerateArray())
        {
            var context = $"{name} input={input}";
            var expected = TakeCheck(input);
            string? error = expected.ValueKind == JsonValueKind.Object && expected.TryGetProperty("throws", out var type)
                ? type.GetString() : null;
            if (error != null && expected.EnumerateObject().Any(p => p.Name is not ("throws" or "contains" or "excludes")))
            {
                throw new InvalidDataException($"{context}: unknown exception check {expected}.");
            }
            try
            {
                object? value;
                try { value = Execute(input); }
                catch (Exception e) when (error != null)
                {
                    if (error != e.GetType().Name && !(error == "IOException" && e is IOException))
                    {
                        throw new ScenarioFailure($"{context}: expected {error}, actual {e.GetType().Name}: {e.Message}");
                    }
                    if (expected.TryGetProperty("contains", out var parts))
                    {
                        Contains(context, e.Message, parts, true);
                    }
                    if (expected.TryGetProperty("excludes", out var excluded))
                    {
                        Contains(context, e.Message, excluded, false);
                    }
                    continue;
                }
                catch (Exception e) { throw new InvalidOperationException(context, e); }
                if (expected.ValueKind == JsonValueKind.Undefined)
                {
                    continue;
                }
                if (error != null)
                {
                    throw new ScenarioFailure($"{context}: expected {error}, operation succeeded.");
                }
                Compare(context, JsonSerializer.SerializeToElement(value), expected);
            }
            catch (ScenarioFailure failure)
            {
                throw new ScenarioFailure(failure.Message, $"checks.{input.Text("as")} = {expected.GetRawText()}");
            }
        }
        if (checks.Count > 0)
        {
            throw new ScenarioFailure($"{name}: unreached checks.", JsonSerializer.Serialize(checks));
        }
    }

    private JsonElement TakeCheck(JsonElement input)
    {
        if (!input.TryGetProperty("as", out var key))
        {
            return default;
        }
        if (checks.Remove(key.GetString()!, out var check))
        {
            return check;
        }
        throw new InvalidDataException($"Missing or reused check {key} for {input}.");
    }

    private static void Contains(string context, string message, JsonElement parts, bool required)
    {
        foreach (var part in parts.EnumerateArray())
        {
            if (message.Contains(part.GetString()!, StringComparison.Ordinal) != required)
            {
                throw new ScenarioFailure($"{context}: contains({part}) expected {required}, actual {message}");
            }
        }
    }

    // 对象只比较 JSON 点名的字段，数组比较完整内容和顺序。
    private static void Compare(string context, JsonElement actual, JsonElement expected)
    {
        if (expected.ValueKind == JsonValueKind.Object && expected.EnumerateObject().Any())
        {
            foreach (var p in expected.EnumerateObject())
            {
                if (actual.ValueKind == JsonValueKind.String && p.Name is "contains" or "excludes")
                {
                    Contains(context, actual.GetString()!, p.Value, p.Name == "contains");
                }
                else if (actual.ValueKind == JsonValueKind.Object && actual.TryGetProperty(p.Name, out var v))
                {
                    Compare(context + "." + p.Name, v, p.Value);
                }
                else
                {
                    throw new ScenarioFailure($"{context}: missing {p.Name} in {actual}.");
                }
            }
        }
        else if (!JsonElement.DeepEquals(actual, expected))
        {
            throw new ScenarioFailure($"{context}: expected {expected.GetRawText()}, actual {actual.GetRawText()}.");
        }
    }

    private void Init(JsonElement data)
    {
        scenario = new BattleScenario("contract", data.GetProperty("duration").GetDecimal(), data.GetProperty("seed").GetUInt64());
        if (data.TryGetProperty("mesh", out var mesh))
        {
            navigationMesh = ReadMesh(mesh);
        }
        actors.Clear();
        sources.Clear();
        if (data.TryGetProperty("heroes", out var heroes))
        {
            foreach (var h in heroes.EnumerateArray())
            {
                AddHero(h);
            }
        }
        if (data.TryGetProperty("setup", out var setup))
        {
            foreach (var change in setup.EnumerateArray())
            {
                sources.Add(scenario.Setup(actors[change.Int("actor")], Change(change)));
            }
        }
    }

    private void AddHero(JsonElement h)
    {
        var seat = h.Int("seat");
        var hero = scenario.Hero($"seat{seat}", seat, h.Int("heroId"), BattleCaseRunner.Vector(h.GetProperty("position")),
            h.TryGetProperty("direction", out var direction) ? BattleCaseRunner.Vector(direction) : null);
        actors.Add(seat, hero);
    }

    private static readonly JsonSerializerOptions OperationFields = new() { IncludeFields = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static BattleChange Change(JsonElement data)
    {
        var kind = data.EnumValue<BattleChangeKind>("op");
        if (kind >= BattleChangeKind.ApplyDamage)
        {
            return data.Deserialize<BattleCase.Operation>(OperationFields)!.CombatChange();
        }
        return new BattleChange(kind, data.Int("amount"), data.TryGetProperty("attribute", out _) ? Modifier(data) : default);
    }

    private static BattleCommand Command(JsonElement c)
    {
        var target = c.TryGetProperty("target", out var t) ? BattleCaseRunner.Target(t) : BattleTarget.None;
        var slot = c.TryGetProperty("slot", out _) ? c.EnumValue<AbilitySlot>("slot") : default;
        var stick = c.Field("stick");
        uint grant = c.TryGetProperty("overrideBuffInstanceId", out var source) ? source.GetUInt32() : 0;
        return c.Text("op") switch
        {
            "Move" => BattleCommand.MoveDirection(stick[0].GetSByte(), stick[1].GetSByte()),
            "Cast" => BattleCommand.CastAbility(slot, target, grant),
            "Begin" => BattleCommand.BeginAbility(slot, target, grant),
            "Release" => BattleCommand.ReleaseAbility(slot, (uint)c.Int("begin"), target),
            "Cancel" => BattleCommand.CancelAbility(slot, (uint)c.Int("begin")),
            _ => throw new InvalidDataException($"Unknown command {c}.")
        };
    }

    private void Schedule(JsonElement c)
    {
        var actor = actors[c.Int("actor")];
        var at = scenario.At(c.GetProperty("at").GetDecimal());
        if (Enum.TryParse<BattleChangeKind>(c.Text("op"), out _))
        {
            var source = c.Text("op") is "Update" or "Remove" && c.TryGetProperty("handle", out var h) ? sources[h.GetInt32() - 1] : null;
            sources.Add(at.Change(actor, Change(c), source));
            return;
        }
        var action = at.Send(actor, Command(c));
        var receipt = TakeCheck(c);
        if (receipt.ValueKind == JsonValueKind.Undefined)
        {
            return;
        }
        if (receipt.EnumerateObject().Any(p => p.Name is not ("result" or "status")))
        {
            throw new InvalidDataException($"Unknown receipt check {receipt}.");
        }
        action.Expect(receipt.EnumValue<BattleCommandResult>("result"),
            receipt.TryGetProperty("status", out _) ? receipt.EnumValue<BattleTargetStatus>("status") : null);
    }

    private object? Execute(JsonElement input)
    {
        string op = input.Text("op");
        int seat = input.Int("actor", 1);
        switch (op)
        {
            case "schedule":
                foreach (var item in input.GetProperty("commands").EnumerateArray())
                {
                    Schedule(item);
                }
                break;
            case "start":
                run = Own(scenario.Start(assets, input.Flag("record") ? bytes : null));
                if (input.TryGetProperty("name", out var name))
                {
                    runs.Add(name.GetString()!, run);
                }
                break;
            case "select": run = runs[input.Text("name")]; break;
            case "close": run.Dispose(); owned.Remove(run); break;
            case "step": run.Step(); break;
            case "complete": run.Complete(); break;
            case "until":
                var end = BattleSimulationRunner.FrameAt(input.GetProperty("at").GetDecimal());
                while (run.Runner.CurrentFrameID < end) run.Step();
                break;
            case "state": return State(Hero(Battle, seat));
            case "activate":
                Battle.GetSystem<BattleIntentSystem>().OnAbilityActivated(Hero(Battle, seat), (uint)input.Int("sequence"));
                break;
            case "scene": return Scene(input);
            case "command": return CommandOperation(input);
            case "target": return TargetOperation(input, Hero(Battle, seat));
            case "config": return Config(input);
            case "graph": return GraphOperation(input, seat);
            case "rule": return Rule(input);
            case "network": return Network(input, seat);
            case "navigation": return Navigation(input);
            case "recording": return Recording(input, seat);
            case "modifier": return Modify(input, seat);
            case "resource":
                object? result = null;
                int repeat = input.Int("repeat", 1);
                if (repeat < 1 || repeat > BattleMessageLimits.MaxEventsPerFrame)
                {
                    throw new InvalidDataException($"Invalid resource repeat {repeat}.");
                }
                for (int i = 0; i < repeat; i++)
                {
                    result = Resource(input, Hero(Battle, seat));
                }
                return result;
            case "eventCount": return Battle.FrameEvents.Length;
            case "observe": Observe(input, Hero(Battle, seat)); break;
            case "events": return events;
#if DEBUG
            case "gm": return Gm(input, Hero(Battle, seat));
            case "settlementGm":
                return BattleSettlementCommands.Execute(Hero(Battle, seat), input.Int("target"), input.Text("action"),
                    input.Field("type").ToString(), input.Field("value").ToString(), input.Field("extra").ToString(), input.Field("tags").ToString());
#endif
            default: throw new InvalidDataException($"Unknown operation {op}.");
        }
        return null;
    }
}
