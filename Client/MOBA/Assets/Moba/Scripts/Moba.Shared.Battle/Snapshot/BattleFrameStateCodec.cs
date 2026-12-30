using System;
using System.IO;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>每个权威逻辑步仅采集一次。两份公共载荷均从同一对快照生成。</summary>
    public sealed class BattleFrameEncoder
    {
        private readonly BattleInstance _battle;
        private readonly BattleInitData _init;
        private readonly BattleEntitySystem _entities;
        private readonly BattleHeroState.Changes[] _changes = new BattleHeroState.Changes[BattleSeat.Capacity];
        private readonly byte[] _buffer = new byte[BattleHeroState.MaxPayloadBytes];
        private BattleHeroState[] _current = new BattleHeroState[BattleSeat.Capacity];
        private BattleHeroState[] _previous = new BattleHeroState[BattleSeat.Capacity];
        private BattleWorldState _world, _lastWorld;
        private BattleMask _worldChanges;
        private const ushort WorldBit = 1 << BattleSeat.Capacity;
        private ulong _frameID;
        private int _changed;
        private BattleEvent[] _events;

        public BattleFrameEncoder(BattleInstance battle)
        {
            _battle = battle;
            _entities = battle.GetSystem<BattleEntitySystem>();
            _init = battle.GetSystem<BattleInitDataSystem>().Data;
        }

        public void PrepareFrame()
        {
            if (_battle.CurrentFrameID != _frameID + 1)
            {
                throw new InvalidOperationException("Battle snapshots require consecutive completed frames.");
            }
            _frameID = _battle.CurrentFrameID;
            _events = _battle.Events.Completed;
            (_previous, _current) = (_current, _previous);
            _changed = 0;
            _lastWorld = _world;
            _world = _battle.GetSystem<BattleWorldSnapshotSystem>().World;
            if (_frameID > 1)
            {
                _worldChanges = _world.Compare(_lastWorld);
                if (_worldChanges.Any) _changed |= WorldBit;
            }
            for (int i = 0; i < _init.Heroes.Count; ++i)
            {
                var hero = (BattleHero)_entities.GetEntity(_init.Heroes[i].EntityId);
                _current[i].CaptureState(hero);
                if (_frameID > 1)
                {
                    _changes[i] = _current[i].Compare(_previous[i]);
                    if (_changes[i].Components.Any)
                    {
                        _changed |= 1 << i;
                    }
                }
            }
        }

        public ReadOnlyMemory<byte> Encode(BattleFrameSnapshotType type)
        {
            bool full = type == BattleFrameSnapshotType.Full;
            if (_frameID == 0 || (!full && _frameID == 1))
            {
                throw new InvalidOperationException("No authoritative baseline for the requested snapshot.");
            }
            int seats = full ? (1 << _init.Heroes.Count) - 1 : _changed;
            if (seats == 0 && _events.Length == 0)
            {
                return ReadOnlyMemory<byte>.Empty;
            }

            var writer = new BattleWriter(_buffer);
            writer.WriteUInt16((ushort)(full ? seats | WorldBit : seats));
            for (int i = 0; i < _init.Heroes.Count; ++i)
            {
                if ((seats & (1 << i)) != 0)
                {
                    _current[i].Write(ref writer, _previous[i], _changes[i], full);
                }
            }
            if (full || _worldChanges.Any) _world.Write(ref writer, _lastWorld, _worldChanges, full);
            BattleEventCodec.Write(ref writer, _events);
            return writer.WrittenSpan.ToArray();
        }
    }

    /// <summary>仅从开局数据和上一权威帧解码到独立暂存区，失败时不发布。</summary>
    public sealed class BattleFrameStateCodec
    {
        private readonly BattleInitData _init;

        private const ushort WorldBit = 1 << BattleSeat.Capacity;
        public BattleFrameStateCodec(BattleInstance battle) => _init = battle.GetSystem<BattleInitDataSystem>().Data;
        internal BattleFrameStateCodec(BattleInitData init) => _init = init;

        public bool TryDecode(BattleFrameSnapshot snapshot, BattleFrameState previous, BattleFrameState destination)
        {
            bool full = snapshot.Type == BattleFrameSnapshotType.Full;
            ulong frameID = snapshot.ServerFrameID;
            if (ReferenceEquals(previous, destination))
            {
                throw new ArgumentException("Cannot overwrite the previous frame.", nameof(destination));
            }
            destination.FrameID = 0;
            destination.World = default;
            destination.FrameEvents = Array.Empty<BattleEvent>();
            if (!full)
            {
                if (previous == null || previous.BattleId != _init.BattleId || previous.FrameID == 0 || previous.FrameID != frameID - 1)
                {
                    return false;
                }
                // 已发布容器不可变，只有解码到变化字段时才创建新副本。
                previous.Heroes.CopyTo(destination.HeroStates);
                destination.World = previous.World;
            }

            try
            {
                if (full || !snapshot.Payload.IsEmpty)
                {
                    var reader = new BattleReader(snapshot.Payload.Span);
                    int mask = reader.ReadUInt16();
                    int all = (1 << _init.Heroes.Count) - 1;
                    if ((mask & ~(all | WorldBit)) != 0 || (full && mask != (all | WorldBit)))
                    {
                        return false;
                    }
                    for (int i = 0; i < _init.Heroes.Count; ++i)
                    {
                        if ((mask & (1 << i)) == 0)
                        {
                            continue;
                        }
                        ref var state = ref destination.HeroStates[i];
                        var basis = _init.Heroes[i].Attributes;
                        if (full)
                        {
                            state = default;
                            state.PathingRadius = _init.Heroes[i].PathingRadius;
                            state.SyncAttributes = basis;
                        }
                        state.Read(ref reader, full);
                        if (!state.Complete(basis, frameID))
                        {
                            return false;
                        }
                    }
                    var world = destination.World;
                    if ((mask & WorldBit) != 0)
                    {
                        world.Read(ref reader, full);
                        if (!world.Validate(_init, frameID, destination.World)) return false;
                        destination.World = world;
                    }
                    // 先合并全部单位，再核对跨实体引用。未变化英雄也可能引用本帧离场的目标。
                    for (int i = 0; i < _init.Heroes.Count; ++i)
                    {
                        ref var state = ref destination.HeroStates[i];
                        state.BindWorld(_init.Heroes[i].EntityId.Value, world);
                        if (!state.ValidateAttack(_init, i, frameID)) return false;
                    }
                    var events = BattleEventCodec.Read(ref reader, _init, world);
                    if (mask == 0 && events.Length == 0)
                    {
                        return false;
                    }
                    reader.RequireEnd();
                    destination.FrameEvents = events;
                }
            }
            catch (InvalidDataException)
            {
                return false;
            }

            destination.BattleId = _init.BattleId;
            destination.FrameID = frameID;
            return true;
        }
    }
}
