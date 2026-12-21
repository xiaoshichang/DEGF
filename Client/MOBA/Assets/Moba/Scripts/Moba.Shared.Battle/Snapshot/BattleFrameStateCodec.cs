using System;
using System.IO;
using FixedNumerics;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>帧载荷按席位组织，组件负责自己的字段。解码只读取开局条件、权威基准和本次载荷。</summary>
    public sealed class BattleFrameStateCodec
    {
        private const int PosePrecision = 10000;
        private const int MaxHeroBytes = 16 + BattleMovementCodec.MaxStateBytes + BattleAttributeCodec.MaxStateBytes;
        private readonly BattleInstance _battle;
        private readonly BattleInitData _init;

        public BattleFrameStateCodec(BattleInstance battle)
        {
            _battle = battle;
            _init = battle.GetSystem<BattleInitDataSystem>().Data;
        }

        /// <summary>服务端帧末采集。全量与差异共用同一组变化标记，采集顺序不影响结果。</summary>
        public ReadOnlyMemory<byte> Capture(BattleFrameSnapshotType type)
        {
            bool full = type == BattleFrameSnapshotType.Full;
            ulong frameID = _battle.CurrentFrameID;
            var entities = _battle.GetSystem<BattleEntitySystem>();
            int mask = 0;
            for (int i = 0; i < _init.Heroes.Count; ++i)
            {
                if (full || entities.GetEntity(_init.Heroes[i].EntityId).ChangedFrameID == frameID)
                {
                    mask |= 1 << i;
                }
            }
            if (mask == 0)
            {
                return ReadOnlyMemory<byte>.Empty;
            }

            Span<byte> buffer = stackalloc byte[2 + BattleSeat.Capacity * MaxHeroBytes];
            var writer = new BattleWriter(buffer);
            writer.WriteUInt16((ushort)mask);
            for (int i = 0; i < _init.Heroes.Count; ++i)
            {
                if ((mask & (1 << i)) == 0)
                {
                    continue;
                }
                var hero = (BattleHero)entities.GetEntity(_init.Heroes[i].EntityId);
                var state = hero.CaptureState();
                writer.WriteVector2Int32(state.Position, PosePrecision);
                writer.WriteVector2Int32(state.Direction, PosePrecision);
                BattleMovementCodec.WriteState(ref writer, state.Movement, full, frameID);
                BattleAttributeCodec.WriteState(ref writer, state.Attributes, full, hero.AttributeComponent.ChangedFrameID == frameID);
            }
            return writer.WrittenSpan.ToArray();
        }

        /// <summary>写入独立暂存区。失败后不发布暂存数据，不修改基准、历史或实体。</summary>
        public bool TryDecode(BattleFrameSnapshot snapshot, BattleFrameState previous, BattleFrameState destination)
        {
            bool full = snapshot.Type == BattleFrameSnapshotType.Full;
            ulong frameID = snapshot.ServerFrameID;
            if (ReferenceEquals(previous, destination))
            {
                throw new ArgumentException("Cannot overwrite the previous frame.", nameof(destination));
            }
            destination.FrameID = 0;
            if (!full)
            {
                if (previous == null || previous.BattleId != _init.BattleId || previous.FrameID == 0 || previous.FrameID != frameID - 1)
                {
                    return false;
                }
                previous.Heroes.CopyTo(destination.HeroStates);
            }

            try
            {
                if (full || !snapshot.Payload.IsEmpty)
                {
                    var reader = new BattleReader(snapshot.Payload.Span);
                    int mask = reader.ReadUInt16();
                    int all = (1 << _init.Heroes.Count) - 1;
                    if ((mask & ~all) != 0 || (full && mask != all))
                    {
                        return false;
                    }
                    for (int i = 0; i < _init.Heroes.Count; ++i)
                    {
                        if ((mask & (1 << i)) == 0)
                        {
                            continue;
                        }
                        var position = reader.ReadVector2Int32(PosePrecision);
                        var direction = reader.ReadVector2Int32(PosePrecision);
                        var movement = full ? default : destination.HeroStates[i].Movement;
                        if (!BattleMovementCodec.InMap(position) || direction == FixedVector2.Zero
                            || !BattleMovementCodec.TryReadState(ref reader, ref movement, full, frameID, position))
                        {
                            return false;
                        }
                        if (!BattleAttributeCodec.TryReadState(ref reader, full, _init.Heroes[i].Attributes, destination.HeroStates[i].Attributes,
                            movement.Speed, out var attributes))
                        {
                            return false;
                        }
                        destination.HeroStates[i] = new BattleHeroState(position, direction, movement, attributes);
                    }
                    reader.RequireEnd();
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
