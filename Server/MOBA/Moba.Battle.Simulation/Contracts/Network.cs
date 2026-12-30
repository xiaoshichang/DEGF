using FixedTick;
using System.Text.Json;
using FixedNumerics;

namespace Moba.Battle.Simulation;

internal sealed partial class ContractRun
{
    private readonly BattleEventCursor cursor = new();
    private NetworkFrames frames = null!;
    private BattleInstance client = null!;
    private BattleFrameStateCodec codec = null!;
    private BattleFrameState baseline = null!;
    private FixedVector2 predicted;
    private BattleSimulationRunner? simulation;
    private PlayerInputQueue queue = null!;
    private ulong session;
    private InputHook hook = null!;
    private InputHook serverHook = null!;

    private static BattleInput Encode(JsonElement d)
    {
        if (!BattleCommandCodec.TryEncode(d.GetProperty("sequence").GetUInt32(), d.GetProperty("frame").GetUInt64(),
                Command(d.GetProperty("command")), out _, out var input))
        {
            throw new InvalidDataException($"Cannot encode {d}.");
        }
        return input;
    }

    private sealed class InputHook(JsonElement data, PlayerInputQueue? queue = null) : BattleSystem
    {
        internal object? Before { get; private set; }
        internal ClientBasicAttackPrediction? Attack;
        internal uint Acknowledged;
        internal ulong Baseline;
        private readonly Dictionary<uint, ClientBasicAttackPrediction.Request?> _first = new();

        public override void FixedTick(in FixedFrameContext context)
        {
            var intents = Battle.GetSystem<BattleIntentSystem>();
            queue?.Process(context, intents);
            if (!data.TryGetProperty("local", out var local))
            {
                return;
            }
            if (Attack != null && Hero(Battle, data.Int("actor", 1)).SimulationMode != BattleEntitySimulationMode.Prediction)
            {
                return;
            }
            foreach (var item in local.EnumerateArray())
            {
                ulong due = item.GetProperty("frame").GetUInt64();
                if (Attack != null)
                {
                    var sequence = item.GetProperty("sequence").GetUInt32();
                    if (sequence <= Acknowledged || Math.Max(due, Baseline + 1) != context.FrameID)
                    {
                        continue;
                    }
                    _first.TryGetValue(sequence, out var first);
                    Attack.ProcessInput(Encode(item), ref first);
                    _first[sequence] = first;
                    continue;
                }
                if (due != context.FrameID)
                {
                    continue;
                }
                var hero = Hero(Battle, item.Int("actor", 1));
                Before = State(hero);
                if (item.TryGetProperty("resource", out var change))
                {
                    Resource(change, hero);
                }
                if (item.Flag("direct"))
                {
                    intents.ProcessCommand(hero.Id, (uint)item.Int("sequence"), Command(item.GetProperty("command")));
                }
                else
                {
                    intents.ProcessInput(hero.Id, Encode(item));
                }
            }
            Attack?.FinishInput();
        }
    }

    private sealed class Proxy : IDisposable
    {
        internal readonly BattleInstance Client = new();
        public void Dispose() => Client.UnInit();
    }

    private void Advance(ulong end)
    {
        while (client.CurrentFrameID < end)
            client.FixedTick(new FixedFrameContext(client.CurrentFrameID + 1, BattleInstance.FrameRate));
    }

    private object? Network(JsonElement d, int seat)
    {
        int frame = d.Int("frame");
        switch (d.Text("action"))
        {
            case "server":
                session = (ulong)d.Int("session");
                queue = new PlayerInputQueue(Hero(Battle, seat).Id, current => current == session);
                serverHook = new InputHook(d, queue);
                simulation = Own(new BattleSimulationRunner(run.Init, assets.Map, serverHook));
                break;
            case "enqueue":
                queue.Enqueue(d.GetProperty("session").GetUInt64(), d.GetProperty("earliest").GetUInt64(), Encode(d));
                break;
            case "session": session = d.GetProperty("session").GetUInt64(); break;
            case "progress":
                return queue.TryGetProgress(d.GetProperty("session").GetUInt64(), out var ack, out var margin)
                    ? new { ack, margin } : null;
            case "clear": Battle.GetSystem<BattleIntentSystem>().ClearControl(Hero(Battle, seat).Id); break;
            case "tick":
                simulation!.Step();
                recorder?.EndFrame();
                break;
            case "run": simulation!.RunUntil(d.GetProperty("at").GetDecimal()); return serverHook.Before;
            case "capture":
                frames = new NetworkFrames(run, d.TryGetProperty("full", out var full) ? full.Deserialize<int[]>() : null);
                break;
            case "history":
                var history = new FrameHistory<BattleFrameState>(d.Int("capacity"), () => new BattleFrameState());
                BattleFrameState? previous = null;
                var counts = new List<int>();
                for (int i = 1; i <= frame; ++i)
                {
                    var destination = history.Add((ulong)i);
                    if (!codec.TryDecode(frames.Packets[i], previous, destination))
                    {
                        throw new ScenarioFailure($"Failed to decode frame {i} into history.");
                    }
                    counts.Add(destination.Events.Length);
                    previous = destination;
                }
                return counts;
            case "payload": return Convert.ToHexString(frames.Packets[frame].Payload.Span);
            case "decodePayload":
                var packet = frames.Packets[frame];
                var changed = new BattleFrameSnapshot(packet.ServerFrameID, packet.ServerTimeUs, 0, BattleFrameSnapshot.NoInputMargin,
                    packet.Type, Convert.FromHexString(d.Text("hex")));
                return codec.TryDecode(changed, frames.States[frame - 1], new BattleFrameState());
            case "abilityEvents":
                return frames.States[frame].Events.ToArray().Where(e => e.AbilityId != 0)
                    .Select(e => new { type = e.Type.ToString(), ability = e.AbilityId, projectileDefId = e.ProjectileDefId });
            case "skillEvents":
                return frames.States[frame].Events.ToArray()
                    .Where(e => e.Type is BattleEventType.SkillCommitted or BattleEventType.SkillHit)
                    .Select(e => new { type = e.Type.ToString(), slot = e.Slot.ToString(), projectileDefId = e.ProjectileDefId,
                        point = Position(e.Point), projectileId = e.ProjectileId, destroyed = e.ProjectileDestroyed });
            case "consume":
                var result = new List<object>();
                cursor.Align((ulong)d.Int("oldest", 1));
                cursor.Advance((ulong)frame, id =>
                {
                    var events = d.Flag("fromReplay") ? file.Seek((int)id).Events : frames.States[id].Events;
                    for (int i = 0; i < events.Length; ++i)
                    {
                        var item = events[i];
                        result.Add(new { frame = id, sequence = i, type = item.Type.ToString(), target = item.Target.Value, amount = item.Amount });
                    }
                });
                return result;
            case "seekEvents": cursor.Reset((ulong)frame); break;
            case "clientEventCount": return client.FrameEvents.Length;
            case "snapshot":
                var state = frames.States[frame].Heroes[seat - 1];
                return new { position = Position(state.Position), control = state.Movement.Control.ToString(),
                    pathingRadius = (decimal)state.PathingRadius, collisionRadius = (decimal)state.CollisionRadius,
                    moveSpeed = (decimal)state.Attributes.MoveSpeed, attackInterval = (decimal)state.Attributes.AttackIntervalSeconds };
            case "proxy":
                client = Own(new Proxy()).Client;
                hook = new InputHook(d);
                client.Init(d.Flag("fromReplay") ? file.Init : run.Init, assets.Map, BattleEntitySimulationMode.Proxy, hook);
                codec = new BattleFrameStateCodec(client);
                if (d.Flag("predict"))
                {
                    Hero(client, seat).SetPredicted(true);
                }
                if (d.Flag("preview"))
                {
                    hook.Attack = new ClientBasicAttackPrediction(Hero(client, seat));
                }
                break;
            case "apply": client.ApplyProxyState(frames.States[frame]); break;
            case "restore":
                if (hook.Attack != null)
                {
                    // 一次收包可以按序处理多帧，只用最新一帧恢复和重放。
                    if (d.TryGetProperty("batch", out var batch))
                    {
                        foreach (var snapshot in batch.EnumerateArray())
                        {
                            hook.Attack.Observe(frames.States[snapshot.Int("frame")], (uint)snapshot.Int("ack"));
                        }
                    }
                    var authority = frames.States[frame];
                    client.ApplyProxyState(authority);
                    hook.Baseline = authority.FrameID;
                    if (d.TryGetProperty("ack", out var cumulative))
                    {
                        hook.Acknowledged = cumulative.GetUInt32();
                    }
                    hook.Attack.Observe(authority, hook.Acknowledged);
                    hook.Attack.Restore();
                }
                client.RestoreFrame(frames.States[frame]);
                break;
            case "preview":
                var preview = hook.Attack!;
                var sample = frames.States[frame];
                var progress = preview.Sample(sample.Heroes[seat - 1], sample.FrameID,
                    frame / (double)BattleInstance.FrameRate, client.CurrentFrameID / (double)BattleInstance.FrameRate);
                var localHero = Hero(client, seat);
                return new
                {
                    sequence = preview.Current.CommandSeq, target = preview.Current.Target.EntityId.Value,
                    action = preview.ConfirmedActionSequence, cancelled = preview.CancelledActionSequence,
                    start = (decimal)preview.Current.StartTime,
                    paused = preview.IsPaused, progress = progress.HasValue ? Math.Round(progress.Value, 5) : (double?)null,
                    direction = Position(localHero.Transform.Direction), local = State(localHero), events = client.FrameEvents.Length
                };
            case "releaseControl":
                hook.Attack!.Clear();
                Hero(client, seat).SetPredicted(false);
                client.ApplyProxyState(frames.States[frame]);
                break;
            case "advance": Advance((ulong)frame); break;
            case "client": return State(Hero(client, seat));
            case "matches": return Hero(client, seat).Transform.Position == frames.States[frame].Heroes[seat - 1].Position;
            case "decode": return codec.TryDecode(frames.Packets[frame], file.Seek(d.Int("baseline")), new BattleFrameState());
            case "predict":
                baseline = file.Seek(d.Int("baseline"));
                client.ApplyProxyState(baseline);
                client.RestoreFrame(baseline);
                Advance((ulong)frame);
                predicted = Hero(client, seat).Transform.Position;
                return predicted == file.Seek(frame).Heroes[seat - 1].Position;
            case "receive":
                while (baseline.FrameID < (ulong)frame)
                {
                    var next = new BattleFrameState();
                    if (!codec.TryDecode(frames.Packets[(int)baseline.FrameID + 1], baseline, next))
                    {
                        throw new ScenarioFailure($"Broken snapshot chain after {baseline.FrameID}.");
                    }
                    baseline = next;
                }
                client.ApplyProxyState(baseline);
                int other = d.Int("proxy");
                bool proxyMatches = baseline.Heroes[other - 1].Position == Hero(client, other).Transform.Position;
                client.RestoreFrame(baseline);
                bool restored = baseline.Heroes[seat - 1].Position == Hero(client, seat).Transform.Position;
                int end = d.Int("advance");
                Advance((ulong)end);
                var position = Hero(client, seat).Transform.Position;
                return new { proxyMatches, restored, matchesPrediction = position == predicted,
                    matchesReplay = position == file.Seek(end).Heroes[seat - 1].Position };
            default: throw new InvalidDataException($"Unknown network action {d}.");
        }
        return null;
    }
}
