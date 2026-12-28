namespace Moba.Battle.Simulation;

/// <summary>同步专项直接采集联机载荷，独立于只记录输入的战斗录像。</summary>
internal sealed class NetworkFrames
{
    internal BattleFrameSnapshot[] Packets { get; }
    internal BattleFrameState[] States { get; }

    private static void CompareHeroes(BattleFrameState left, BattleFrameState right, int step)
    {
        for (int i = 0; i < left.Heroes.Length; ++i)
        {
            ref readonly var a = ref left.Heroes[i];
            ref readonly var b = ref right.Heroes[i];
            if (!a.Action.Equals(b.Action) || a.Movement.IsBlocked != b.Movement.IsBlocked || a.Movement.Control != b.Movement.Control)
            {
                throw new ScenarioFailure($"Snapshot action or movement differs at step {step}, seat {i + 1}.");
            }
            if (a.AttackCommandSeq != b.AttackCommandSeq || a.ConsumeOnRelease != b.ConsumeOnRelease ||
                a.LockedTargetId != b.LockedTargetId || a.NextAttackTime != b.NextAttackTime ||
                !a.MoveIntent.Equals(b.MoveIntent) || a.Direction != b.Direction || a.ProjectileCount != b.ProjectileCount ||
                !a.CurrentAnimation.Equals(b.CurrentAnimation) || !a.PreviousAnimation.Equals(b.PreviousAnimation))
            {
                throw new ScenarioFailure($"Snapshot intent, attack clock, animation or projectile count differs at step {step}, seat {i + 1}.");
            }
            for (var slot = AbilitySlot.Skill1; slot <= AbilitySlot.Skill3; ++slot)
            {
                if (a.CooldownEnd(slot) != b.CooldownEnd(slot))
                {
                    throw new ScenarioFailure($"Cooldown {slot} differs at step {step}, seat {i + 1}.");
                }
            }
            if (a.BuffCount != b.BuffCount || a.Movement.Speed != b.Movement.Speed)
            {
                throw new ScenarioFailure($"Buff count or speed differs at step {step}, seat {i + 1}.");
            }
            for (int j = 0; j < a.BuffCount; ++j)
            {
                if (!a.Buff(j).Equals(b.Buff(j)))
                {
                    throw new ScenarioFailure($"Buff {j} differs at step {step}, seat {i + 1}.");
                }
            }
            for (int j = 0; j < a.ProjectileCount; ++j)
            {
                if (!a.Projectile(j).Equals(b.Projectile(j)))
                {
                    throw new ScenarioFailure($"Projectile {j} differs at step {step}, seat {i + 1}.");
                }
            }
            if (a.LifeState != b.LifeState || a.RespawnTime != b.RespawnTime || a.Health != b.Health || a.Mana != b.Mana ||
                a.PhysicalShield != b.PhysicalShield || a.MagicalShield != b.MagicalShield || a.UniversalShield != b.UniversalShield ||
                a.Position != b.Position)
            {
                throw new ScenarioFailure($"Snapshot life state differs at step {step}, seat {i + 1}.");
            }
        }
    }

    internal void CompareReplay(BattleReplayFile replay)
    {
        if (replay.Count + 1 != States.Length)
        {
            throw new ScenarioFailure("Replay and snapshots have different durations.");
        }
        for (int i = 1; i < States.Length; ++i)
        {
            var actual = replay.Seek(i);
            CompareHeroes(States[i], actual, i);
            if (!actual.Events.SequenceEqual(States[i].Events))
            {
                throw new ScenarioFailure($"Replay events differ at step {i}.");
            }
        }
    }

    internal NetworkFrames(ScenarioRun run, int[]? fullSteps = null)
    {
        var battle = run.Runner.Battle;
        var encoder = new BattleFrameEncoder(battle);
        var decoder = new BattleFrameStateCodec(battle);
        Packets = new BattleFrameSnapshot[run.EndFrame + 1];
        States = new BattleFrameState[Packets.Length];
        for (int i = 1; i < Packets.Length; ++i)
        {
            run.Step();
            encoder.PrepareFrame();
            var type = i == 1 || fullSteps?.Contains(i) == true ? BattleFrameSnapshotType.Full : BattleFrameSnapshotType.Delta;
            var packet = new BattleFrameSnapshot((ulong)i, i * 1000000L / BattleInstance.FrameRate,
                0, BattleFrameSnapshot.NoInputMargin, type, encoder.Encode(type));
            if (!BattleFrameSnapshotCodec.TryEncode(packet, out var message) || !BattleFrameSnapshotCodec.TryDecode(message, out Packets[i]))
            {
                throw new ScenarioFailure($"Invalid snapshot envelope at {i}.");
            }
            States[i] = new BattleFrameState();
            if (!decoder.TryDecode(Packets[i], States[i - 1], States[i]))
            {
                throw new ScenarioFailure($"Failed to decode snapshot {i}.");
            }
            if (i > 1 && type == BattleFrameSnapshotType.Full)
            {
                // 同一步为不同会话编码 Full 和 Delta，第二次编码仍要看到完整结果。
                var delta = new BattleFrameSnapshot((ulong)i, packet.ServerTimeUs, 0, BattleFrameSnapshot.NoInputMargin,
                    BattleFrameSnapshotType.Delta, encoder.Encode(BattleFrameSnapshotType.Delta));
                var other = new BattleFrameState();
                if (!decoder.TryDecode(delta, States[i - 1], other) || !other.Events.SequenceEqual(States[i].Events))
                {
                    throw new ScenarioFailure($"Full and Delta events differ at {i}.");
                }
                CompareHeroes(States[i], other, i);
            }
            if (!battle.FrameEvents.SequenceEqual(States[i].Events))
            {
                throw new ScenarioFailure($"Events differ after snapshot decoding at {i}.");
            }
        }
        run.Complete();
    }
}
