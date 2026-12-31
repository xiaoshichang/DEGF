using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>测试和回放共用输入部分。检查条件由测试工具读取，不参与模拟。</summary>
    [DataContract]
    public sealed partial class BattleCase
    {
        [DataMember(Name = "duration")] public decimal Duration;
        [DataMember(Name = "initial", IsRequired = true)] public InitialState Initial;
        [DataMember(Name = "inputs", IsRequired = true)] public Operation[] Inputs;
        [DataMember(Name = "variants")] public BattleCase[] Variants;

        [DataContract]
        public sealed class InitialState
        {
            [DataMember(Name = "battleId")] public Guid? BattleId;
            [DataMember(Name = "startTimeUs")] public long StartTimeUs;
            [DataMember(Name = "navigationVersion")] public int NavigationVersion;
            [DataMember(Name = "mapHash")] public string MapHash;
            [DataMember(Name = "seed", IsRequired = true)] public ulong Seed;
            [DataMember(Name = "heroes", IsRequired = true)] public Hero[] Heroes;
            [DataMember(Name = "setup", EmitDefaultValue = false)] public Operation[] Setup;
        }

        [DataContract]
        public sealed class Hero
        {
            [DataMember(Name = "seat", IsRequired = true)] public int Seat;
            [DataMember(Name = "entityId")] public uint EntityId;
            [DataMember(Name = "avatarId")] public Guid AvatarId;
            [DataMember(Name = "heroId", IsRequired = true)] public int HeroId;
            [DataMember(Name = "position", IsRequired = true)] public decimal[] Position;
            [DataMember(Name = "direction")] public decimal[] Direction;
        }

        [DataContract]
        public sealed class Target
        {
            [DataMember(Name = "direction")] public decimal[] Direction;
            [DataMember(Name = "point")] public decimal[] Point;
            [DataMember(Name = "unit")] public int? Unit;
            [DataMember(Name = "second")] public int? Second;

            public BattleTarget Resolve()
            {
                if ((Direction == null ? 0 : 1) + (Point == null ? 0 : 1) + (Unit.HasValue ? 1 : 0) != 1 ||
                    (Second.HasValue && !Unit.HasValue))
                {
                    throw new InvalidDataException("Expected exactly one direction, point or unit target.");
                }
                if (Direction != null)
                {
                    return BattleTarget.FromDirection(Vector(Direction));
                }
                if (Point != null)
                {
                    return BattleTarget.FromPoint(Vector(Point));
                }
                var first = new BattleEntityId(checked((uint)Unit.Value));
                return Second.HasValue ? BattleTarget.FromEntityPair(first, new BattleEntityId(checked((uint)Second.Value)))
                    : BattleTarget.FromEntity(first);
            }
        }

        [DataContract]
        public sealed partial class Operation
        {
            [DataMember(Name = "at")] public decimal? At;
            [DataMember(Name = "actor", EmitDefaultValue = false)] public int Actor;
            [DataMember(Name = "op", IsRequired = true)] public string Op;
            [DataMember(Name = "stick", EmitDefaultValue = false)] public sbyte[] Stick;
            [DataMember(Name = "slot", EmitDefaultValue = false)] public string Slot;
            [DataMember(Name = "target", EmitDefaultValue = false)] public Target Target;
            [DataMember(Name = "begin", EmitDefaultValue = false)] public uint? Begin;
            [DataMember(Name = "overrideBuffInstanceId", EmitDefaultValue = false)] public uint OverrideBuffInstanceId;
            [DataMember(Name = "amount", EmitDefaultValue = false)] public decimal? Amount;
            [DataMember(Name = "type", EmitDefaultValue = false)] public string Type;
            [DataMember(Name = "tags", EmitDefaultValue = false)] public string[] Tags;
            [DataMember(Name = "duration", EmitDefaultValue = false)] public decimal? Duration;
            [DataMember(Name = "penetration", EmitDefaultValue = false)] public int? Penetration;
            [DataMember(Name = "attribute", EmitDefaultValue = false)] public string Attribute;
            [DataMember(Name = "modifier", EmitDefaultValue = false)] public string Modifier;
            [DataMember(Name = "magnitude", EmitDefaultValue = false)] public decimal? Magnitude;
            [DataMember(Name = "handle", EmitDefaultValue = false)] public ulong? Handle;

            public BattleChange CombatChange()
            {
                var kind = Parse<BattleChangeKind>(Op);
                if (kind < BattleChangeKind.ApplyDamage)
                {
                    throw new InvalidDataException("Expected a settlement operation.");
                }
                return new BattleChange(kind, this);
            }

            internal int ResourceAmount()
            {
                if (Amount.HasValue && Amount != (int)Amount.Value)
                {
                    throw new InvalidDataException("Expected integer resource amount.");
                }
                return (int)(Amount ?? 0);
            }

            internal ReplayOperation Compile(int step, ref uint sequence, ref ulong lastHandle)
            {
                var actor = Id(Actor);
                if (OverrideBuffInstanceId != 0 && Op is not ("Cast" or "Begin"))
                {
                    throw new InvalidDataException($"Unexpected override for {Op}.");
                }
                bool change = Enum.TryParse<BattleChangeKind>(Op, out var kind)
                    && Enum.IsDefined(typeof(BattleChangeKind), kind) && kind.ToString() == Op;
                if (change && kind >= BattleChangeKind.ApplyDamage)
                {
                    return new ReplayOperation(ReplayOperationKind.Change, actor, change: CombatChange());
                }
                if (Type != null || Tags != null || Duration.HasValue || Penetration.HasValue)
                {
                    throw new InvalidDataException($"Unexpected settlement arguments for {Op}.");
                }
                bool modify = change && kind is BattleChangeKind.Add or BattleChangeKind.Update;
                bool source = change && kind is BattleChangeKind.Update or BattleChangeKind.Remove;
                bool resource = change && !modify && !source;
                if (modify != (Attribute != null) || modify != (Modifier != null) || modify != Magnitude.HasValue ||
                    source != Handle.HasValue || resource != Amount.HasValue || (Op == "Move") != (Stick != null) ||
                    (!change && Op != "Move") != (Slot != null) || (Op is "Release" or "Cancel") != Begin.HasValue ||
                    (Target != null && Op is not ("Begin" or "Cast" or "Release")))
                {
                    throw new InvalidDataException($"Invalid arguments for {Op} on seat {Actor}.");
                }
                if (change)
                {
                    var modifier = modify ? new BattleAttributeModifier(Parse<BattleAttributeId>(Attribute),
                        Parse<BattleModifierOp>(Modifier), (FixedPoint)Magnitude.Value) : default;
                    ulong handle = kind == BattleChangeKind.Add ? ++lastHandle : Handle ?? 0;
                    return new ReplayOperation(ReplayOperationKind.Change, actor,
                        change: new BattleChange(kind, ResourceAmount(), modifier, handle));
                }
                if (step == 0)
                {
                    throw new InvalidDataException("Player commands must be scheduled in inputs.");
                }
                var slot = Slot == null ? default : Parse<AbilitySlot>(Slot);
                var target = Target?.Resolve() ?? default;
                var command = Op switch
                {
                    "Move" when Stick.Length == 2 => BattleCommand.MoveDirection(Stick[0], Stick[1]),
                    "Cast" => BattleCommand.CastAbility(slot, target, OverrideBuffInstanceId),
                    "Begin" => BattleCommand.BeginAbility(slot, target, OverrideBuffInstanceId),
                    "Release" => BattleCommand.ReleaseAbility(slot, Begin.Value, target),
                    "Cancel" => BattleCommand.CancelAbility(slot, Begin.Value),
                    _ => throw new InvalidDataException($"Invalid operation {Op}.")
                };
                if (!BattleCommandCodec.TryEncode(++sequence, (ulong)step, command, out _, out var input))
                {
                    throw new InvalidDataException($"Invalid command {Op} at {At}s for seat {Actor}.");
                }
                return new ReplayOperation(ReplayOperationKind.Command, actor, input);
            }
        }

        // 旧场景和录像用控制短名，导出统一写完整标签。战斗规则表只接受完整标签。
        public static BattleTag ParseControlTag(string value) =>
            BattleStatusRule.ParseTag(value?.Contains(".") == true ? value : $"{BattleTags.State_Control.Name}.{value}");

        internal static T Parse<T>(string value) where T : struct, Enum =>
            Enum.TryParse<T>(value, out var result) && Enum.IsDefined(typeof(T), result) && result.ToString() == value
                ? result : throw new InvalidDataException($"Invalid {typeof(T).Name}: {value}.");

        private static BattleEntityId Id(int seat) => seat >= 1 && seat <= BattleSeat.Capacity
            ? new BattleEntityId((uint)seat) : throw new InvalidDataException($"Invalid seat {seat}.");

        private static FixedVector2 Vector(decimal[] values) => values?.Length == 2
            ? new FixedVector2((FixedPoint)values[0], (FixedPoint)values[1])
            : throw new InvalidDataException("Expected a two-dimensional vector.");

        // 主场景直接使用文件名，其他参数组使用 file.json#1、file.json#2。
        public static bool TryParsePath(string path, out string file, out int variant)
        {
            file = path;
            variant = 0;
            if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            int index = path.LastIndexOf(".json#", StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return false;
            }
            if (!int.TryParse(path.Substring(index + 6), out variant) || variant < 1)
            {
                throw new InvalidDataException("Expected a positive case variant number after #.");
            }
            file = path.Substring(0, index + 5);
            return true;
        }

        public static BattleCase Load(string path, int variant = 0)
        {
            using var stream = File.OpenRead(path);
            var main = Read(stream);
            if (variant == 0)
            {
                return main;
            }
            if (variant < 0 || main.Variants == null || variant > main.Variants.Length)
            {
                throw new InvalidDataException($"Unknown battle case variant {variant}.");
            }
            return main.Variants[variant - 1];
        }

        public static BattleCase Read(Stream stream)
        {
            try
            {
                return (BattleCase)new DataContractJsonSerializer(typeof(BattleCase)).ReadObject(stream)
                    ?? throw new InvalidDataException("Missing battle case.");
            }
            catch (SerializationException e) { throw new InvalidDataException("Invalid battle JSON.", e); }
        }

        public static int StepAt(decimal seconds) => checked((int)decimal.Ceiling(seconds * BattleInstance.FrameRate));

        public BattleReplayFile Simulate(IReadOnlyDictionary<int, HeroDefinition> definitions, BattleNavigationMap map,
            Action<BattleInstance, ReplayFrame> inspect = null)
        {
            if (Initial?.Heroes == null || Initial.Heroes.Length == 0 || Inputs == null)
            {
                throw new InvalidDataException("Missing initial heroes or inputs.");
            }
            if (IsRecording)
            {
                return Replay(definitions, map, inspect);
            }
            int steps = StepAt(Duration);
            BattleReplayFile.ValidateDuration(steps);
            var lineup = new HeroInitData[BattleSeat.Capacity];
            var seats = new HashSet<int>();
            foreach (var hero in Initial.Heroes)
            {
                if (hero == null)
                {
                    throw new InvalidDataException("Missing hero.");
                }
                var id = Id(hero.Seat);
                if (!seats.Add(hero.Seat) || !definitions.TryGetValue(hero.HeroId, out var definition))
                {
                    throw new InvalidDataException($"Duplicate seat or unknown hero at seat {hero.Seat}.");
                }
                var direction = hero.Direction == null
                    ? (hero.Seat <= BattleSeat.TeamSize ? FixedVector2.UnitX : -FixedVector2.UnitX)
                    : Vector(hero.Direction).Normalized;
                lineup[hero.Seat - 1] = new HeroInitData(new BattleSeat(hero.Seat, Guid.Empty, hero.HeroId),
                    id, Vector(hero.Position), direction, definition);
            }
            for (int i = 1; i <= lineup.Length; ++i)
            {
                if (seats.Contains(i))
                {
                    continue;
                }
                var seat = BattleSeat.Fill(i, definitions);
                lineup[i - 1] = HeroInitData.AtSpawn(seat, Id(i), definitions[seat.HeroId]);
            }

            var init = new BattleInitData(Guid.NewGuid(), Initial.Seed, 1, lineup);
            var sequences = new uint[lineup.Length];
            var handles = new ulong[lineup.Length];
            var batches = new Dictionary<int, ReplayOperation[]>();
            var setup = Initial.Setup ?? Array.Empty<Operation>();
            if (setup.Any(o => o == null || o.At.HasValue) || Inputs.Any(o => o == null || !o.At.HasValue || o.At < 0 || o.At > Duration))
            {
                throw new InvalidDataException("Only timeline inputs require 'at' within the case duration.");
            }
            // 稳定排序保留同一英雄的声明顺序。外部修改在步前，玩家输入按实体编号处理。
            foreach (var group in setup.Concat(Inputs.OrderBy(o => o.At)).GroupBy(o =>
                         o.At.HasValue ? Math.Max(1, StepAt(o.At.Value)) : 0))
            {
                var operations = new List<ReplayOperation>();
                foreach (var op in group)
                {
                    if (!seats.Contains(op.Actor))
                    {
                        throw new InvalidDataException($"Undeclared actor {op.Actor}.");
                    }
                    if (op.Target?.Unit is int target && !seats.Contains(target) &&
                        Enum.TryParse<BattleChangeKind>(op.Op, out var kind) && kind >= BattleChangeKind.ApplyDamage)
                    {
                        throw new InvalidDataException($"Undeclared settlement target {target}.");
                    }
                    operations.Add(op.Compile(group.Key, ref sequences[op.Actor - 1], ref handles[op.Actor - 1]));
                }
                var commands = operations.Where(o => o.Kind == ReplayOperationKind.Command).OrderBy(o => o.Entity.Value);
                if (commands.GroupBy(o => o.Entity).Any(g => g.Count() > BattleInput.MaxCommandsPerFrame))
                {
                    throw new InvalidDataException($"Too many commands at step {group.Key}.");
                }
                batches.Add(group.Key, operations.Where(o => o.Kind == ReplayOperationKind.Change).Concat(commands).ToArray());
            }
            return new BattleReplayFile(init, map, steps, batches, inspect);
        }
    }
}
