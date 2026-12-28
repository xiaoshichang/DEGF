using System.Runtime.CompilerServices;
using FixedNumerics;

namespace Moba.Battle.Simulation;

public sealed class ScenarioModifier;
internal sealed record ScenarioChange(ulong Frame, decimal Time, ScenarioHero Actor, BattleChange Change,
    ScenarioModifier? Source, ScenarioModifier Key);

/// <summary>断言按需读取值副本，跨步比较不保留实体引用。</summary>
public readonly record struct HeroSample(BattleEntityId Id, BattleHeroState State, BattleAbilityIntent? Ability,
    BattleMovementMode Mode, int Corners, ulong PathId, BattleChaseFailure Failure)
{
    public BattleMovementControl Control => State.Movement.Control;
    public FixedVector2 Position => State.Position;
}

internal sealed record ScenarioCheck(ScenarioHero Actor, decimal Start, decimal End, bool Any,
    string Field, string Expected, Func<HeroSample, string?> Compare)
{
    internal ulong First => BattleSimulationRunner.FrameAt(Start);
    internal ulong Last => BattleSimulationRunner.FrameAt(End);
}

public readonly struct ScenarioAssertions(BattleScenario scenario, decimal start, decimal end, bool any)
{
    public void Equal<T>(ScenarioHero hero, Func<HeroSample, T> read, T expected, [CallerArgumentExpression(nameof(read))] string field = "")
    {
        scenario.Checks.Add(new ScenarioCheck(hero, start, end, any, field, expected?.ToString() ?? "null", sample =>
        {
            var actual = read(sample);
            return EqualityComparer<T>.Default.Equals(actual, expected) ? null : actual?.ToString() ?? "null";
        }));
    }

    public void Near(ScenarioHero hero, FixedVector2 position, FixedPoint tolerance)
    {
        if (tolerance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance));
        }
        scenario.Checks.Add(new ScenarioCheck(hero, start, end, any, "Position", $"{position} ± {tolerance}",
            s => FixedVector2.WithinDistance(s.Position, position, tolerance) ? null : s.Position.ToString()));
    }
}

public sealed class ScenarioFailure(string message, string? condition = null) : Exception(message)
{
    public string? Condition { get; } = condition;
}

/// <summary>一次执行拥有独立的输入进度、修正句柄与断言结果。复用场景时重新创建该对象。</summary>
public sealed class ScenarioRun : IDisposable
{
    private readonly BattleScenario _scenario;
    private readonly ScenarioPlan _plan;
    private readonly BattleScenarioInput _input;
    private readonly ScenarioCheck[] _checks;
    private readonly bool[] _done;
    private readonly ScenarioChange[] _changes;
    private readonly Dictionary<ScenarioModifier, BattleModifierHandle> _handles = new();
    private int _changeIndex;
    private int _checked;
    private readonly BattleRecorder? _recorder;
    public BattleSimulationRunner Runner { get; }
    public BattleInitData Init { get; }
    public ulong EndFrame { get; }

    internal ScenarioRun(BattleScenario scenario, BattleInitData init, BattleNavigationMap map, ScenarioPlan plan, Stream? recording)
    {
        Init = init;
        _scenario = scenario;
        _plan = plan;
        EndFrame = BattleSimulationRunner.FrameAt(scenario.Duration);
        _input = new BattleScenarioInput(plan);
        _checks = scenario.Checks.ToArray();
        _done = new bool[_checks.Length];
        foreach (var check in _checks)
        {
            plan.Id(check.Actor);
        }
        _changes = scenario.Changes.OrderBy(x => x.Frame).ThenBy(x => x.Time).ToArray();
        var active = new Dictionary<ScenarioModifier, ScenarioHero>();
        foreach (var item in _changes)
        {
            plan.Id(item.Actor);
            if (item.Change.Kind == BattleChangeKind.Add)
            {
                active.Add(item.Key, item.Actor);
            }
            if (item.Change.Kind is BattleChangeKind.Remove or BattleChangeKind.Update)
            {
                if (item.Source == null || !active.TryGetValue(item.Source, out var owner) || !ReferenceEquals(owner, item.Actor))
                {
                    throw new ArgumentException("Modifier requires an active Add operation on the same actor.");
                }
                if (item.Change.Kind == BattleChangeKind.Remove)
                {
                    active.Remove(item.Source);
                }
            }
            else if (item.Source != null)
            {
                throw new ArgumentException("Unexpected modifier source.");
            }
        }
        Runner = new BattleSimulationRunner(init, map, _input);
        try
        {
            if (recording != null)
            {
                _recorder = new BattleRecorder(Runner.Battle, recording);
            }
            ApplyChanges(0);
            Runner.Battle.EndInitialSetup();
            _recorder?.EndInitial();
            CheckState(0);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public Receipt Result(ScenarioAction action) => _input.Results[action];

    private BattleHero Hero(ScenarioHero actor) =>
        (BattleHero)Runner.Battle.GetSystem<BattleEntitySystem>().GetEntity(_plan.Id(actor));

    public HeroSample Read(ScenarioHero actor)
    {
        var hero = Hero(actor);
        var movement = hero.Movement;
        return new(hero.Id, hero.CaptureState(), hero.Intent.AbilityIntent, movement.State.Mode, movement.RemainingPath.Length,
            movement.State.PathID, movement.LastChaseFailure);
    }

    private void ApplyChanges(ulong frame)
    {
        while (_changeIndex < _changes.Length && _changes[_changeIndex].Frame == frame)
        {
            var item = _changes[_changeIndex++];
            var handle = item.Change.Apply(Hero(item.Actor), item.Source == null ? default : _handles[item.Source]);
            if (handle.IsValid)
            {
                _handles.Add(item.Key, handle);
            }
        }
    }

    private ScenarioFailure Failure(ScenarioHero hero, string requested, string field, string expected, string actual)
    {
        var recent = _plan.Ordered.Take(_input.Results.Count).Where(e => ReferenceEquals(e.Action.Hero, hero)).TakeLast(4)
            .Select(e => $"#{e.Input.CommandSeq} {(BattleCommandType)e.Input.CommandType}={Result(e.Action).Result}");
        return new ScenarioFailure($"{_scenario.Name} seed={_scenario.Seed} requested={requested}s step={Runner.CurrentFrameID} " +
            $"actor={hero.Name} entity={_plan.Id(hero).Value} {field}: expected {expected}, actual {actual}. Recent: {string.Join(", ", recent)}");
    }

    private void CheckState(ulong frame)
    {
        for (int i = 0; i < _checks.Length; i++)
        {
            var check = _checks[i];
            if (_done[i] || frame < check.First)
            {
                continue;
            }
            string? mismatch = check.Compare(Read(check.Actor));
            if (mismatch != null && (!check.Any || frame == check.Last))
            {
                throw Failure(check.Actor, $"{check.Start}..{check.End}", check.Field, check.Expected, mismatch);
            }
            _done[i] = check.Any ? mismatch == null : frame == check.Last;
        }
    }

    public void Step()
    {
        if (Runner.CurrentFrameID >= EndFrame)
        {
            throw new InvalidOperationException("Scenario already complete.");
        }
        ApplyChanges(Runner.CurrentFrameID + 1);
        Runner.Step();
        _recorder?.EndFrame();
        while (_checked < _input.Results.Count)
        {
            var entry = _plan.Ordered[_checked++];
            var result = Result(entry.Action);
            if (entry.Expected != result.Result || (entry.Status.HasValue && entry.Status != result.Target?.Status))
            {
                throw Failure(entry.Action.Hero, entry.Action.Time.ToString(), $"Command #{result.Sequence}",
                    $"{entry.Expected} {entry.Status}", $"{result.Result} {result.Target?.Status} {result.Target?.Failure}");
            }
        }
        CheckState(Runner.CurrentFrameID);
    }

    public void Complete()
    {
        while (Runner.CurrentFrameID < EndFrame) Step();
        if (_checked != _plan.Ordered.Count || _changeIndex != _changes.Length || _done.Contains(false))
        {
            throw new ScenarioFailure($"{_scenario.Name} ended with unconsumed inputs, changes or assertions.");
        }
    }

    public void Dispose()
    {
        try { _recorder?.Dispose(); }
        finally { Runner.Dispose(); }
    }
}
