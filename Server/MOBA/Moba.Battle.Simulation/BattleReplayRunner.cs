using FixedTick;

namespace Moba.Battle.Simulation;

/// <summary>只消费历史上实际执行的事件。倒退时从开局重建，绝不把同步快照当作模拟检查点。</summary>
public sealed class BattleReplayRunner : IDisposable
{
    private sealed class ReplayInput : BattleSystem
    {
        internal ReplayEvent[] Events = [];
        internal string? Difference;

        public override void FixedTick(in FixedFrameContext context)
        {
            var intents = Battle.GetSystem<BattleIntentSystem>();
            foreach (var item in Events)
            {
                if (item.Kind == ReplayEventKind.ClearControl)
                {
                    intents.ClearControl(item.Entity);
                }
                else if (item.Kind == ReplayEventKind.Command)
                {
                    var actual = intents.ProcessInput(item.Entity, item.Input);
                    if (actual != item.Result)
                    {
                        Difference = $"entity={item.Entity.Value} seq={item.Input.CommandSeq} expected={item.Result} actual={actual}";
                        break;
                    }
                }
            }
        }
    }

    private readonly BattleReplayFile _file;
    private readonly uint _lastId;
    private readonly Dictionary<(BattleEntityId, ulong), BattleModifierHandle> _handles = new();
    private ReplayInput _input;
    private BattleSimulationRunner _runner;
    private BattleFrameEncoder _encoder;
    public BattleInstance Battle => _runner.Battle;
    public int Current => checked((int)_runner.CurrentFrameID);

    public BattleReplayRunner(BattleReplayFile file)
    {
        if (!file.MatchesLogicBuild) throw new InvalidDataException("Battle logic build mismatch.");
        _file = file;
        _lastId = file.Init.Heroes.Max(h => h.EntityId.Value);
        _input = new ReplayInput();
        _runner = new BattleSimulationRunner(file.Init, file.Map, _input);
        _encoder = new BattleFrameEncoder(Battle);
    }

    public void Seek(decimal seconds)
    {
        int step = checked((int)BattleSimulationRunner.FrameAt(seconds));
        if (step > _file.Count) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (step < Current)
        {
            _runner.Dispose();
            _handles.Clear();
            _input = new ReplayInput();
            _runner = new BattleSimulationRunner(_file.Init, _file.Map, _input);
            _encoder = new BattleFrameEncoder(Battle);
        }
        while (Current < step) Step();
    }

    public void Step()
    {
        int step = Current + 1;
        var frame = _file.Read(step);
        var entities = Battle.GetSystem<BattleEntitySystem>();
        foreach (var item in frame.Events)
        {
            if (!entities.TryGetEntity(item.Entity, out var entity) || entity is not BattleHero hero)
                throw new InvalidDataException($"step={step} unknown actor {item.Entity.Value}");
            if (item.Kind == ReplayEventKind.Unbind) Battle.GetSystem<BattleIntentSystem>().ClearControl(item.Entity);
            if (item.Kind == ReplayEventKind.Change) ApplyChange(hero, item.Change, step);
        }

        _input.Events = frame.Events;
        _runner.Step();
        if (_input.Difference != null) throw new InvalidDataException($"step={step} {_input.Difference}");
        foreach (var item in frame.Events)
        {
            if (item.Kind != ReplayEventKind.Probe) continue;
#if DEBUG
            var attributes = ((BattleHero)entities.GetEntity(item.Entity)).Attributes;
            if (item.Probe == -1) attributes.ResetPropertyProbe();
            else attributes.ApplyPropertyProbe(item.Probe);
#else
            throw new InvalidDataException($"step={step} debug probe in release recording.");
#endif
        }
        _encoder.PrepareFrame();
        var full = _encoder.Encode(BattleFrameSnapshotType.Full);
        var actual = BattleStateDigest.Capture(Battle, full.Span, _lastId);
        if (actual.Sync != frame.Digest.Sync || actual.Simulation != frame.Digest.Simulation)
        {
            throw new InvalidDataException($"step={step} expected sync={frame.Digest.Sync:X16} simulation={frame.Digest.Simulation:X16} " +
                $"actual sync={actual.Sync:X16} simulation={actual.Simulation:X16}");
        }
        var payload = frame.Snapshot.Type == BattleFrameSnapshotType.Full ? full : _encoder.Encode(frame.Snapshot.Type);
        if (!payload.Span.SequenceEqual(frame.Snapshot.Payload.Span))
            throw new InvalidDataException($"step={step} {frame.Snapshot.Type} snapshot mismatch.");
    }

    private void ApplyChange(BattleHero hero, BattleChange change, int step)
    {
        var key = (hero.Id, change.Handle);
        if (change.Kind is BattleChangeKind.Remove or BattleChangeKind.Update)
        {
            if (!_handles.TryGetValue(key, out var source))
                throw new InvalidDataException($"step={step} entity={hero.Id.Value} unknown modifier {change.Handle}");
            change.Apply(hero, source);
            if (change.Kind == BattleChangeKind.Remove) _handles.Remove(key);
            return;
        }
        var handle = change.Apply(hero);
        if (handle.Value != change.Handle)
            throw new InvalidDataException($"step={step} entity={hero.Id.Value} expected modifier {change.Handle}, actual {handle.Value}");
        if (handle.IsValid) _handles.Add(key, handle);
    }

    public void Dispose() => _runner.Dispose();
}

public sealed record StateDifference(string Field, ulong? Expected, ulong? Actual)
{
    public static StateDifference? First(IReadOnlyDictionary<string, ulong> expected, IReadOnlyDictionary<string, ulong> actual)
    {
        foreach (var (key, value) in expected)
        {
            if (!actual.TryGetValue(key, out var other)) return new(key, value, null);
            if (value != other) return new(key, value, other);
        }
        foreach (var (key, value) in actual)
        {
            if (!expected.ContainsKey(key)) return new(key, null, value);
        }
        return null;
    }
}
