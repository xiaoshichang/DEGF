using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using FixedNumerics;

namespace Moba.Battle
{
    public sealed partial class BattleCase
    {
        public bool IsRecording => Initial?.BattleId != null;

        public sealed partial class Operation
        {
            // 实战按实际消费顺序保存原始载荷，保留序号间隙、被拒绝的请求和会话切换。
            [DataMember(Name = "sequence", EmitDefaultValue = false)] public uint? Sequence;
            [DataMember(Name = "targetFrame", EmitDefaultValue = false)] public ulong? TargetFrame;
            [DataMember(Name = "commandType", EmitDefaultValue = false)] public byte? CommandType;
            [DataMember(Name = "payload", EmitDefaultValue = false)] public byte[] Payload;
            [DataMember(Name = "probe", EmitDefaultValue = false)] public int? Probe;

            internal ReplayOperation RecordedOperation()
            {
                if (Actor <= 0)
                {
                    throw new InvalidDataException("Missing recorded input actor.");
                }
                var id = new BattleEntityId((uint)Actor);
                switch (Op)
                {
                    case "Command":
                        if (!Sequence.HasValue || !TargetFrame.HasValue || !CommandType.HasValue || Payload == null ||
                            !BattleInputCodec.TryEncode(Sequence.Value, TargetFrame.Value, CommandType.Value, Payload, out _, out var input))
                        {
                            throw new InvalidDataException("Invalid recorded input.");
                        }
                        return new ReplayOperation(ReplayOperationKind.Command, id, input);
                    case "Probe" when Probe.HasValue:
                        return new ReplayOperation(ReplayOperationKind.Probe, id, probe: Probe.Value);
                    case "ClearControl": return new ReplayOperation(ReplayOperationKind.ClearControl, id);
                    case "Unbind": return new ReplayOperation(ReplayOperationKind.Unbind, id);
                }
                var kind = Parse<BattleChangeKind>(Op);
                if (kind >= BattleChangeKind.ApplyDamage)
                {
                    return new ReplayOperation(ReplayOperationKind.Change, id, change: CombatChange());
                }
                bool hasHandle = kind is BattleChangeKind.Add or BattleChangeKind.Update or BattleChangeKind.Remove;
                if (hasHandle ? !Handle.HasValue || Handle == 0 : !Amount.HasValue)
                {
                    throw new InvalidDataException($"Missing handle or amount for {Op}.");
                }
                var modifier = kind is BattleChangeKind.Add or BattleChangeKind.Update
                    ? new BattleAttributeModifier(Parse<BattleAttributeId>(Attribute), Parse<BattleModifierOp>(Modifier),
                        (FixedPoint)(Magnitude ?? throw new InvalidDataException("Missing magnitude."))) : default;
                return new ReplayOperation(ReplayOperationKind.Change, id,
                    change: new BattleChange(kind, ResourceAmount(), modifier, Handle ?? 0));
            }
        }

        private BattleReplayFile Replay(IReadOnlyDictionary<int, HeroDefinition> definitions, BattleNavigationMap map,
            Action<BattleInstance, ReplayFrame> inspect)
        {
            if (Initial.Heroes.Length != BattleSeat.Capacity || Initial.Setup != null || Variants != null || Duration != 0)
            {
                throw new InvalidDataException("Invalid recorded lineup or setup.");
            }
            if (Initial.NavigationVersion != BattleNavigationMap.AlgorithmVersion || Initial.MapHash != map.ContentHash.ToString("X16"))
            {
                throw new InvalidDataException($"Recording uses incompatible Lane map or navigation version ({Initial.MapHash}, {Initial.NavigationVersion}).");
            }
            var heroes = new HeroInitData[BattleSeat.Capacity];
            for (int i = 0; i < heroes.Length; ++i)
            {
                var h = Initial.Heroes[i];
                if (h == null || h.Seat != i + 1 || !definitions.TryGetValue(h.HeroId, out var definition))
                {
                    throw new InvalidDataException($"Invalid recorded seat {i + 1}.");
                }
                heroes[i] = new HeroInitData(new BattleSeat(h.Seat, h.AvatarId, h.HeroId), new BattleEntityId(h.EntityId),
                    Vector(h.Position), Vector(h.Direction), definition);
            }
            var init = new BattleInitData(Initial.BattleId.Value, Initial.Seed, Initial.StartTimeUs, heroes);

            // 结束标记保留末次操作后的空白时段，不进入战斗指令或回执列表。
            if (Inputs.Length == 0 || Inputs[^1]?.Op != "End" || Inputs[^1].At == null || Inputs[^1].Actor != 0)
            {
                throw new InvalidDataException("Missing final End input.");
            }
            decimal end = Inputs[^1].At.Value;
            int steps = StepAt(end);
            BattleReplayFile.ValidateDuration(steps);
            var batches = new Dictionary<int, ReplayOperation[]>();
            int previous = -1;
            var operations = new List<ReplayOperation>();
            for (int i = 0; i < Inputs.Length - 1; ++i)
            {
                var op = Inputs[i];
                if (op?.At == null || op.At < 0 || op.At > end)
                {
                    throw new InvalidDataException("Invalid input time.");
                }
                int step = StepAt(op.At.Value);
                if (i > 0 && op.At < Inputs[i - 1].At)
                {
                    throw new InvalidDataException("Inputs out of order.");
                }
                if (step != previous)
                {
                    if (previous >= 0)
                    {
                        batches.Add(previous, operations.ToArray());
                    }
                    previous = step;
                    operations.Clear();
                }
                if (operations.Count >= 65536)
                {
                    throw new InvalidDataException("Too many recorded inputs.");
                }
                operations.Add(op.RecordedOperation());
            }
            if (previous >= 0)
            {
                batches.Add(previous, operations.ToArray());
            }
            return new BattleReplayFile(init, map, steps, batches, inspect);
        }
    }
}
