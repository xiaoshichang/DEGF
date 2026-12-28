using FixedNumerics;
using FixedTick;

namespace Moba.Battle.Simulation;

public sealed record ScenarioHero(string Name, int Seat, int HeroId, FixedVector2 Position, FixedVector2 Direction);
public sealed record Receipt(BattleEntityId Executor, uint Sequence, BattleCommandResult Result, BattleTargetResult? Target);

public sealed class ScenarioAction
{
    internal readonly decimal Time;
    internal readonly ScenarioHero Hero;
    internal readonly Func<ScenarioPlan, BattleCommand> Build;
    internal BattleCommandResult Expected = BattleCommandResult.Accepted;
    internal BattleTargetStatus? TargetStatus;

    internal ScenarioAction(decimal time, ScenarioHero hero, Func<ScenarioPlan, BattleCommand> build)
    {
        Time = time;
        Hero = hero;
        Build = build;
    }

    public ScenarioAction Expect(BattleCommandResult result, BattleTargetStatus? target = null)
    {
        Expected = result;
        TargetStatus = target;
        return this;
    }
}

internal sealed record ScheduledInput(ulong Frame, BattleEntityId Executor, BattleInput Input, ScenarioAction Action,
    BattleCommandResult Expected, BattleTargetStatus? Status);

/// <summary>只保留已编译的值和用例内引用，不缓存战斗实体。</summary>
internal sealed class ScenarioPlan
{
    internal readonly Dictionary<ScenarioHero, BattleEntityId> Ids = new(ReferenceEqualityComparer.Instance);
    internal readonly Dictionary<ScenarioAction, ScheduledInput> Inputs = new();
    internal readonly List<ScheduledInput> Ordered = new();

    internal BattleEntityId Id(ScenarioHero hero) => Ids.TryGetValue(hero, out var id)
        ? id : throw new ArgumentException($"Unknown scenario actor {hero.Name}.");

    internal void Compile(IEnumerable<ScenarioAction> actions)
    {
        var sequences = new Dictionary<BattleEntityId, uint>();
        // LINQ 稳定排序使同一角色同一时刻保留声明顺序。跨角色沿用正式服实体 ID 顺序。
        var ordered = actions.OrderBy(a => BattleScenario.StepAt(a.Time)).ThenBy(a => Id(a.Hero).Value).ThenBy(a => a.Time);
        int count = 0;
        foreach (var action in ordered)
        {
            var frame = BattleScenario.StepAt(action.Time);
            var id = Id(action.Hero);
            if (Ordered.Count == 0 || Ordered[^1].Frame != frame || Ordered[^1].Executor != id)
            {
                count = 0;
            }
            if (++count > BattleInput.MaxCommandsPerFrame)
            {
                throw new ArgumentException($"Input budget exceeded for {action.Hero.Name} at {action.Time}s.");
            }
            uint seq = sequences[id] = checked(sequences.GetValueOrDefault(id) + 1);
            if (!BattleCommandCodec.TryEncode(seq, frame, action.Build(this), out _, out var input))
            {
                throw new ArgumentException($"Invalid command for {action.Hero.Name} at {action.Time}s.");
            }
            var entry = new ScheduledInput(frame, id, input, action, action.Expected, action.TargetStatus);
            Inputs.Add(action, entry);
            Ordered.Add(entry);
        }
    }
}

internal sealed class BattleScenarioInput(ScenarioPlan plan) : BattleSystem
{
    private int _cursor;
    internal readonly Dictionary<ScenarioAction, Receipt> Results = new();

    public override void FixedTick(in FixedFrameContext context)
    {
        var intents = Battle.GetSystem<BattleIntentSystem>();
        while (_cursor < plan.Ordered.Count && plan.Ordered[_cursor].Frame == context.FrameID)
        {
            var item = plan.Ordered[_cursor++];
            var result = intents.ProcessInput(item.Executor, item.Input, out var target);
            Results.Add(item.Action, new Receipt(item.Executor, item.Input.CommandSeq, result, target));
        }
    }
}

public sealed class BattleScenario
{
    private readonly List<ScenarioHero> _heroes = new();
    private readonly List<ScenarioAction> _actions = new();
    internal readonly List<ScenarioCheck> Checks = new();
    internal readonly List<ScenarioChange> Changes = new();
    public string Name { get; }
    public ulong Seed { get; }
    public decimal Duration { get; }

    public BattleScenario(string name, decimal duration, ulong seed = 100)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(duration);
        Name = name;
        Duration = duration;
        Seed = seed;
    }

    public ScenarioHero Hero(string name, int seat, int heroId, FixedVector2 position, FixedVector2? direction = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (seat is < 1 or > BattleSeat.Capacity || _heroes.Any(h => h.Name == name || h.Seat == seat))
        {
            throw new ArgumentException($"Duplicate name or invalid/duplicate seat: {name}, {seat}.");
        }
        var facing = direction ?? (seat <= BattleSeat.TeamSize ? FixedVector2.UnitX : -FixedVector2.UnitX);
        if (facing == default)
        {
            throw new ArgumentException("Zero spawn direction.");
        }
        var actor = new ScenarioHero(name, seat, heroId, position, facing.Normalized);
        _heroes.Add(actor);
        return actor;
    }

    internal static ulong StepAt(decimal time) => Math.Max(1UL, BattleSimulationRunner.FrameAt(time));

    public ScenarioTime At(decimal seconds)
    {
        if (seconds < 0 || seconds > Duration)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds));
        }
        return new ScenarioTime(this, seconds);
    }

    internal ScenarioAction Add(decimal time, ScenarioHero actor, Func<ScenarioPlan, BattleCommand> build)
    {
        var action = new ScenarioAction(time, actor, build);
        _actions.Add(action);
        return action;
    }

    public ScenarioAssertions CheckInitial() => new(this, 0, 0, false);
    public ScenarioAssertions Throughout(decimal start, decimal end) => Interval(start, end, false);
    public ScenarioAssertions Eventually(decimal start, decimal end) => Interval(start, end, true);

    private ScenarioAssertions Interval(decimal start, decimal end, bool any)
    {
        if (start <= 0 || end < start || end > Duration)
        {
            throw new ArgumentException($"Invalid check interval [{start}, {end}].");
        }
        return new ScenarioAssertions(this, start, end, any);
    }

    public ScenarioModifier Setup(ScenarioHero actor, BattleChange change) => Change(0, actor, change, null, true);

    internal ScenarioModifier Change(decimal time, ScenarioHero actor, BattleChange change, ScenarioModifier? source, bool initial)
    {
        var key = new ScenarioModifier();
        Changes.Add(new ScenarioChange(initial ? 0 : StepAt(time), time, actor, change, source, key));
        return key;
    }

    public ScenarioRun Start(BattleAssets assets, Stream? recording = null)
    {
        var plan = new ScenarioPlan();
        var ids = new BattleEntityIdAllocator();
        var heroes = new HeroInitData[BattleSeat.Capacity];
        for (int i = 0; i < heroes.Length; i++)
        {
            var actor = _heroes.Find(h => h.Seat == i + 1);
            var seat = actor == null ? BattleSeat.Fill(i + 1, assets.Heroes) : new BattleSeat(i + 1, Guid.Empty, actor.HeroId);
            var id = ids.Allocate();
            var definition = assets.Heroes[seat.HeroId];
            if (actor == null)
            {
                heroes[i] = HeroInitData.AtSpawn(seat, id, definition);
            }
            else
            {
                plan.Ids.Add(actor, id);
                heroes[i] = new HeroInitData(seat, id, actor.Position, actor.Direction, definition);
            }
        }
        plan.Compile(_actions);
        var init = new BattleInitData(Guid.NewGuid(), Seed, 1, heroes);
        return new ScenarioRun(this, init, assets.Map, plan, recording);
    }

    public void Run(BattleAssets assets)
    {
        using var run = Start(assets);
        run.Complete();
    }
}

public readonly struct ScenarioTime(BattleScenario scenario, decimal time)
{
    public ScenarioAction Send(ScenarioHero hero, BattleCommand command) => scenario.Add(time, hero, _ => command);
    public ScenarioAction Move(ScenarioHero hero, sbyte x, sbyte y) => Send(hero, BattleCommand.MoveDirection(x, y));
    public ScenarioAction ReleaseStick(ScenarioHero hero) => Move(hero, 0, 0);
    public ScenarioAction Attack(ScenarioHero hero, ScenarioHero? target = null) => Cast(hero, AbilitySlot.BasicAttack, target);
    public ScenarioAction Cast(ScenarioHero hero, AbilitySlot slot, ScenarioHero? target = null) =>
        scenario.Add(time, hero, p => BattleCommand.CastAbility(slot, target == null ? default : BattleTarget.FromEntity(p.Id(target))));

    public ScenarioAction Begin(ScenarioHero hero, AbilitySlot slot, BattleTarget target = default) =>
        Send(hero, BattleCommand.BeginAbility(slot, target));

    public ScenarioAction Release(ScenarioAction begin, BattleTarget target = default) => Finish(begin, target, false);
    public ScenarioAction Cancel(ScenarioAction begin) => Finish(begin, default, true);

    private ScenarioAction Finish(ScenarioAction begin, BattleTarget target, bool cancel) =>
        scenario.Add(time, begin.Hero, p =>
        {
            if (!p.Inputs.TryGetValue(begin, out var item)
                || BattleCommandCodec.Decode(item.Input, out var command) != BattleCommandResult.Accepted
                || command.Type != BattleCommandType.BeginAbility)
            {
                throw new ArgumentException("Expected an earlier Begin action in this scenario.");
            }
            return cancel ? BattleCommand.CancelAbility(command.Slot, item.Input.CommandSeq)
                : BattleCommand.ReleaseAbility(command.Slot, item.Input.CommandSeq, target);
        });

    public ScenarioModifier Change(ScenarioHero hero, BattleChange change, ScenarioModifier? source = null) =>
        scenario.Change(time, hero, change, source, false);

    public ScenarioAssertions Check() => scenario.Throughout(time, time);
}
