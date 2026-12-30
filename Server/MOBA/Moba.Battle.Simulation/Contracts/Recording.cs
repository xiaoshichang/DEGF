using System.Text.Json;
using System.Text.Json.Nodes;

namespace Moba.Battle.Simulation;

internal sealed partial class ContractRun
{
    private readonly MemoryStream bytes = new();
    private BattleRecorder? recorder;
    private BattleReplayFile file = null!;
    private BattleReplayRunner player = null!;
    private readonly Dictionary<ScenarioRun, BattleFrameEncoder> encoders = new();

    private BattleFrameEncoder Encoder(ScenarioRun source)
    {
        if (!encoders.TryGetValue(source, out var encoder))
        {
            encoders.Add(source, encoder = new BattleFrameEncoder(source.Runner.Battle));
        }
        return encoder;
    }

    private BattleStateDigest Digest(ScenarioRun source, Dictionary<string, ulong> fields)
    {
        var encoder = Encoder(source);
        source.Step();
        encoder.PrepareFrame();
        return BattleStateDigest.Capture(source.Runner.Battle, encoder.Encode(BattleFrameSnapshotType.Full).Span,
            (uint)source.Init.Heroes.Count, fields);
    }

    private object? Recording(JsonElement d, int seat)
    {
        int frame = d.Int("frame");
        switch (d.Text("action"))
        {
            case "begin": recorder = Own(new BattleRecorder(Battle, bytes)); break;
            case "finish": recorder!.Dispose(); owned.Remove(recorder); recorder = null; break;
            case "tick": run.Step(); recorder!.EndFrame(); break;
            case "fields":
                using (var document = JsonDocument.Parse(bytes.ToArray()))
                    return document.RootElement.EnumerateObject().Select(p => p.Name).Order().ToArray();
            case "open":
                var data = bytes.ToArray();
                if (d.TryGetProperty("truncate", out var count))
                {
                    Array.Resize(ref data, data.Length - count.GetInt32());
                }
                if (d.TryGetProperty("replace", out var field))
                {
                    var root = JsonNode.Parse(data)!;
                    var node = root;
                    foreach (var key in field.EnumerateArray())
                    {
                        node = key.ValueKind == JsonValueKind.Number ? node[key.GetInt32()]! : node[key.GetString()!]!;
                    }
                    node.ReplaceWith(d.GetProperty("value"));
                    data = JsonSerializer.SerializeToUtf8Bytes(root);
                }
                using (var stream = new MemoryStream(data))
                    file = Own(BattleCase.Read(stream).Simulate(assets.Heroes, assets.Map));
                player = new BattleReplayRunner(file);
                return new { count = file.Count, steps = file.OperationSteps };
            case "sampleAttack":
                var from = file.Seek(frame).Heroes[seat - 1];
                var next = file.Seek(Math.Min(frame + 1, file.Count));
                float alpha = d.TryGetProperty("alpha", out var fraction) ? fraction.GetSingle() : 0;
                var definition = file.Init.Heroes[seat - 1];
                if (alpha >= 1)
                {
                    from = next.Heroes[seat - 1];
                }
                var animation = from.CurrentAnimation;
                var slot = from.Action.Slot;
                var windup = slot == AbilitySlot.BasicAttack ? definition.Attributes.AttackWindupSeconds : definition.Definition[slot].CastPointSeconds;
                var recovery = (from.Action.AbilityId == 0 ? definition.Definition.BasicAttack : definition.Definition.Resolve(slot, from.Action.AbilityId)).RecoverySeconds;
                var shots = new List<object>();
                for (int i = 0; i < from.ProjectileCount; ++i)
                {
                    var shot = from.Projectile(i);
                    var position = shot.Position;
                    if (shot.Slot == AbilitySlot.BasicAttack)
                    {
                        var target = shot.Position;
                        if (next.World.TrySummon(shot.TargetId, out var summon))
                        {
                            target = summon.Position;
                        }
                        else
                        {
                            foreach (var candidate in file.Init.Heroes)
                            {
                                if (candidate.EntityId.Value == shot.TargetId) target = next.Heroes[candidate.Seat.SeatId - 1].Position;
                            }
                        }
                        position = BattleAttackSampling.ProjectilePosition(shot, next.World, target,
                            definition.Definition.Resolve(shot.Slot, shot.AbilityId).Graph.GetProjectile(shot.ProjectileDefId).Speed, alpha);
                    }
                    else if (alpha < 1)
                    {
                        position = BattleAttackSampling.LinearProjectilePosition(shot, alpha);
                    }
                    shots.Add(new { id = shot.Id, position = Position(position) });
                }
                return new { animation = animation.Type.ToString(), action = animation.ActionSequence, shots,
                    progress = animation.Type == BattleAnimationType.Attack
                        ? Math.Round(BattleAttackSampling.ClipProgress(animation.StartTime, windup, recovery,
                            (frame + (double)alpha) / BattleInstance.FrameRate,
                            d.GetProperty("releasePoint").GetDouble()), 5) : (double?)null };
            case "action":
                var action = file.Seek(frame).Heroes[seat - 1].Action;
                return new { sequence = action.ActionSequence, slot = action.Slot.ToString(), phase = action.Phase.ToString(),
                    start = (decimal)action.PhaseStartTime, duration = (decimal)action.PhaseDuration };
            case "read":
                var operations = file.Read(frame).Operations;
                var hero = file.Seek(frame).Heroes[seat - 1];
                return new { count = operations.Length, kinds = operations.Select(e => e.Kind.ToString()).ToArray(),
                    results = operations.Where(e => e.Kind == ReplayOperationKind.Command).Select(e => e.Result.ToString()).ToArray(),
                    health = hero.Health, maxHealth = hero.MaxHealth, mana = hero.Mana,
                    lifeState = hero.LifeState.ToString(), respawnTime = (decimal)hero.RespawnTime, shield = hero.TotalShield,
                    animation = hero.CurrentAnimation.Type.ToString(), events = file.Seek(frame).Events.ToArray().Select(e =>
                        new { type = e.Type.ToString(), source = e.Source.Value, target = e.Target.Value, amount = e.Amount }) };
            case "verify": file.VerifyRepeatability(); break;
            case "compareSnapshots": frames.CompareReplay(file); break;
            case "seek":
                player.Seek(d.GetProperty("at").GetDecimal());
                return new { current = player.Current, cached = ReferenceEquals(file.Seek(player.Current), player.Frame.State) };
            case "step": player.Step(); return player.Current;
            case "play":
                var visited = new List<ulong>();
                while (player.Current < file.Count)
                {
                    player.Step();
                    visited.Add(file.Seek(player.Current).FrameID);
                }
                return visited;
            case "compare":
                var other = runs[d.Text("other")];
                var samples = new List<object>();
                while (run.Runner.CurrentFrameID < (ulong)frame)
                {
                    var left = new Dictionary<string, ulong>();
                    var right = new Dictionary<string, ulong>();
                    var a = Digest(run, left);
                    var b = Digest(other, right);
                    samples.Add(new { sync = a.Sync == b.Sync, simulation = a.Simulation == b.Simulation,
                        difference = StateDifference.First(left, right)?.Field });
                }
                return samples.Distinct().ToArray();
#if DE_DEBUG
            case "probe":
                var encoder = Encoder(run);
                var actor = Hero(Battle, seat);
                var empty = new List<int>();
                var observer = Own(new Proxy()).Client;
                observer.Init(run.Init, assets.Map, BattleEntitySimulationMode.Proxy, new InputHook(d));
                var decoder = new BattleFrameStateCodec(observer);
                BattleFrameState? previous = null;
                foreach (var probe in d.GetProperty("indices").EnumerateArray())
                {
                    run.Step();
                    actor.Attributes.ApplyPropertyProbe(probe.GetInt32());
                    recorder!.Probe(actor.Id, probe.GetInt32());
                    encoder.PrepareFrame();
                    var type = Battle.CurrentFrameID == 1 ? BattleFrameSnapshotType.Full : BattleFrameSnapshotType.Delta;
                    var payload = encoder.Encode(type);
                    if (payload.IsEmpty)
                    {
                        empty.Add(probe.GetInt32());
                    }
                    var snapshot = new BattleFrameSnapshot(Battle.CurrentFrameID, 0, 0, BattleFrameSnapshot.NoInputMargin, type, payload);
                    var state = new BattleFrameState();
                    if (!decoder.TryDecode(snapshot, previous, state))
                    {
                        throw new ScenarioFailure($"Probe decode failed at {probe}.");
                    }
                    observer.ApplyProxyState(state);
                    if (!Hero(observer, seat).Action.Current.Equals(actor.Action.Current))
                    {
                        throw new ScenarioFailure($"Restored action differs at probe {probe}.");
                    }
                    previous = state;
                    recorder.EndFrame();
                }
                return new { supported = BattleEntityAttributeComponent.ProbeSteps, empty };
#endif
            default: throw new InvalidDataException($"Unknown recording operation {d}.");
        }
        return null;
    }
}
