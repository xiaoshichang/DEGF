using System;
using System.Collections.Generic;
using System.IO;
using FixedNumerics;

namespace Moba.Battle
{
    public enum ReplayEventKind : byte { Change, Unbind, Command, ClearControl, Probe }

    /// <summary>Change 和 Unbind 在步前，Command 与 ClearControl 在输入阶段，Probe 在模拟完成后。</summary>
    public readonly struct ReplayEvent
    {
        public readonly ReplayEventKind Kind;
        public readonly BattleEntityId Entity;
        public readonly BattleInput Input;
        public readonly BattleCommandResult Result;
        public readonly BattleChange Change;
        public readonly int Probe;

        internal ReplayEvent(ReplayEventKind kind, BattleEntityId entity, BattleInput input = default,
            BattleCommandResult result = default, BattleChange change = default, int probe = 0)
        {
            Kind = kind;
            Entity = entity;
            Input = input;
            Result = result;
            Change = change;
            Probe = probe;
        }

        internal static ReplayEvent Read(BinaryReader reader)
        {
            var kind = (ReplayEventKind)reader.ReadByte();
            var id = new BattleEntityId(reader.ReadUInt32());
            if (!id.IsValid) throw new InvalidDataException("Missing executor.");
            switch (kind)
            {
                case ReplayEventKind.Command:
                    int length = reader.ReadUInt16();
                    if (length > BattleMessageLimits.MaxInputBytes || !BattleInputCodec.TryDecode(reader.ReadBytes(length), out var input))
                        throw new InvalidDataException("Invalid replay input.");
                    return new ReplayEvent(kind, id, input, (BattleCommandResult)reader.ReadByte());
                case ReplayEventKind.Change:
                    var type = (BattleChangeKind)reader.ReadByte();
                    int amount = reader.ReadInt32();
                    ulong handle = reader.ReadUInt64();
                    var modifier = new BattleAttributeModifier((BattleAttributeId)reader.ReadByte(),
                        (BattleModifierOp)reader.ReadByte(), FixedPoint.FromRaw(reader.ReadInt64()));
                    return new ReplayEvent(kind, id, change: new BattleChange(type, amount, modifier, handle));
                case ReplayEventKind.Probe:
                    return new ReplayEvent(kind, id, probe: reader.ReadInt32());
                case ReplayEventKind.ClearControl:
                case ReplayEventKind.Unbind:
                    return new ReplayEvent(kind, id);
                default:
                    throw new InvalidDataException("Unknown replay event.");
            }
        }

#if DE_SERVER
        internal void Write(BinaryWriter writer)
        {
            writer.Write((byte)Kind);
            writer.Write(Entity.Value);
            if (Kind == ReplayEventKind.Command)
            {
                if (!BattleInputCodec.TryEncode(Input.CommandSeq, Input.TargetFrameID, Input.CommandType, Input.Payload.Span, out var bytes))
                    throw new InvalidDataException("Invalid input.");
                writer.Write((ushort)bytes.Length);
                writer.Write(bytes);
                writer.Write((byte)Result);
            }
            else if (Kind == ReplayEventKind.Change)
            {
                writer.Write((byte)Change.Kind);
                writer.Write(Change.Amount);
                writer.Write(Change.Handle);
                writer.Write((byte)Change.Modifier.Attribute);
                writer.Write((byte)Change.Modifier.Operation);
                writer.Write(Change.Modifier.Magnitude.Raw);
            }
            else if (Kind == ReplayEventKind.Probe) writer.Write(Probe);
        }
#endif
    }

    public sealed class ReplayFrame
    {
        public BattleFrameSnapshot Snapshot { get; internal set; }
        public BattleStateDigest Digest { get; internal set; }
        public ReplayEvent[] Events { get; internal set; }
    }

    /// <summary>MBR1 按逻辑步写入。打开时只索引文件偏移，跳转最多重建两秒的权威状态。</summary>
    public sealed class BattleReplayFile : IDisposable
    {
        internal const uint Magic = 0x3152424D;
        internal const int FullInterval = 2 * BattleInstance.FrameRate;
        private readonly BinaryReader _reader;
        private readonly List<long> _offsets = new();
        private readonly List<int> _eventSteps = new();
        public BattleInitData Init { get; }
        public BattleNavigationMap Map { get; }
        public bool MatchesLogicBuild { get; }
        public int Count => _offsets.Count;
        public IReadOnlyList<int> EventSteps => _eventSteps;

        public BattleReplayFile(Stream stream, IReadOnlyDictionary<int, HeroDefinition> definitions, BattleNavigationMap map,
            bool requireLogicBuild = true)
        {
            _reader = new BinaryReader(stream);
            try
            {
                if (_reader.ReadUInt32() != Magic || _reader.ReadInt32() != BattleInstance.FrameRate)
                    throw new InvalidDataException("Unknown recording format or step rate.");
                var build = new Guid(_reader.ReadBytes(16));
                MatchesLogicBuild = build == typeof(BattleInstance).Module.ModuleVersionId;
                if (requireLogicBuild && !MatchesLogicBuild)
                    throw new InvalidDataException("Battle logic build mismatch.");
                if (_reader.ReadUInt64() != BattleStateDigest.MapHash(map)) throw new InvalidDataException("Map mismatch.");
                Map = map;
                var id = new Guid(_reader.ReadBytes(16));
                if (!BattleInitDataCodec.TryDecode(id, _reader.ReadBytes(BattleInitDataCodec.MessageBytes), definitions, out var init))
                    throw new InvalidDataException("Incompatible snapshot layout, configuration or lineup.");
                Init = init;
                while (true)
                {
                    int length = _reader.ReadInt32();
                    if (length == 0) break;
                    if (length < 28 || length > 1024 * 1024 || length > stream.Length - stream.Position)
                        throw new InvalidDataException("Invalid frame length.");
                    _offsets.Add(stream.Position);
                    if (_reader.ReadInt32() != Count) throw new InvalidDataException("Non-consecutive replay.");
                    stream.Position += 16;
                    int events = _reader.ReadInt32();
                    if (events < 0 || events > (length - 28) / 5) throw new InvalidDataException("Invalid event count.");
                    if (events > 0) _eventSteps.Add(Count);
                    stream.Position += length - 24;
                }
                if (Count == 0 || _reader.ReadInt32() != Count || stream.Position != stream.Length)
                    throw new InvalidDataException("Incomplete replay.");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal static BattleFrameSnapshotType TypeAt(int step) =>
            (step - 1) % FullInterval == 0 ? BattleFrameSnapshotType.Full : BattleFrameSnapshotType.Delta;

        public ReplayFrame Read(int step)
        {
            if (step < 1 || step > Count) throw new ArgumentOutOfRangeException(nameof(step));
            var stream = _reader.BaseStream;
            stream.Position = _offsets[step - 1];
            long end = step < Count ? _offsets[step] - sizeof(int) : stream.Length - 8;
            stream.Position += sizeof(int);
            var digest = new BattleStateDigest(_reader.ReadUInt64(), _reader.ReadUInt64());
            int count = _reader.ReadInt32();
            var events = count == 0 ? Array.Empty<ReplayEvent>() : new ReplayEvent[count];
            int phase = 0;
            for (int i = 0; i < count; i++)
            {
                var item = ReplayEvent.Read(_reader);
                int next = item.Kind switch
                {
                    ReplayEventKind.Change or ReplayEventKind.Unbind => 0,
                    ReplayEventKind.Command or ReplayEventKind.ClearControl => 1,
                    _ => 2
                };
                if (next < phase || stream.Position > end - 4)
                    throw new InvalidDataException($"Invalid event order or size at step {step}.");
                phase = next;
                events[i] = item;
            }
            int length = _reader.ReadInt32();
            if (length < 0 || length > BattleMessageLimits.MaxStatePayloadBytes || stream.Position + length != end)
                throw new InvalidDataException("Invalid snapshot length.");
            var snapshot = new BattleFrameSnapshot((ulong)step, Init.BattleStartTimeUs + (long)step * 1000000 / BattleInstance.FrameRate,
                0, BattleFrameSnapshot.NoInputMargin, TypeAt(step), _reader.ReadBytes(length));
            return new ReplayFrame { Snapshot = snapshot, Digest = digest, Events = events };
        }

        public BattleFrameState Seek(int step)
        {
            if (step < 1 || step > Count) throw new ArgumentOutOfRangeException(nameof(step));
            var codec = new BattleFrameStateCodec(Init);
            var previous = new BattleFrameState();
            var current = new BattleFrameState();
            for (int i = step - (step - 1) % FullInterval; i <= step; ++i)
            {
                if (!codec.TryDecode(Read(i).Snapshot, previous, current))
                    throw new InvalidDataException($"Invalid state at step {i}.");
                (previous, current) = (current, previous);
            }
            return previous;
        }

        public void Dispose() => _reader.Dispose();
    }
}
