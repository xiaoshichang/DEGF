using System;
using System.IO;
using FixedNumerics;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>仅上报目的地。状态按席位掩码写姿态，路径变化或全量时附带剩余拐点。</summary>
    public sealed class BattleMovementCodec
    {
        public const byte Move = 1;
        public const byte Stop = 2;
        public const int MaxCorners = 128;
        private const byte Unchanged = byte.MaxValue;
        private const int Precision = 10000;

        private readonly BattleEntitySystem _entities;
        private readonly BattleInstance _battle;
        private readonly Update[] _updates = new Update[BattleSeat.Capacity];

        private struct Update
        {
            public BattleHero Hero;
            public FixedVector2 Position;
            public FixedVector2 Direction;
            public FixedVector2[] Path;
        }

        public BattleMovementCodec(BattleInstance battle)
        {
            _battle = battle;
            _entities = battle.GetSystem<BattleEntitySystem>();
        }

        public static byte[] WriteTarget(FixedVector2 target)
        {
            var bytes = new byte[8];
            var writer = new BattleWriter(bytes);
            writer.WriteVector2Int32(target, Precision);
            return bytes;
        }

        private static bool InMap(FixedVector2 point) =>
            FixedMath.Abs(point.X) <= BattleNavigationMap.HalfExtent && FixedMath.Abs(point.Y) <= BattleNavigationMap.HalfExtent;

        public static bool TryReadTarget(ReadOnlySpan<byte> bytes, out FixedVector2 target)
        {
            target = default;
            if (bytes.Length != 8)
            {
                return false;
            }
            var reader = new BattleReader(bytes);
            target = reader.ReadVector2Int32(Precision);
            return InMap(target);
        }

        public ReadOnlyMemory<byte> Capture(BattleFrameSnapshotType type)
        {
            bool full = type == BattleFrameSnapshotType.Full;
            ulong frame = _battle.CurrentFrameID;
            int mask = 0;
            var heroes = _battle.GetSystem<BattleInitDataSystem>().Heroes;
            for (int i = 0; i < heroes.Count; ++i)
            {
                var move = ((BattleHero)_entities.GetEntity(heroes[i].EntityId)).Movement;
                if (full || move.PositionChangedFrameID == frame || move.PathChangedFrameID == frame)
                {
                    mask |= 1 << i;
                }
            }
            if (mask == 0)
            {
                return ReadOnlyMemory<byte>.Empty;
            }

            Span<byte> buffer = stackalloc byte[2 + BattleSeat.Capacity * (17 + MaxCorners * 8)];
            var writer = new BattleWriter(buffer);
            writer.WriteUInt16((ushort)mask);
            for (int i = 0; i < heroes.Count; ++i)
            {
                if ((mask & (1 << i)) == 0)
                {
                    continue;
                }
                var hero = (BattleHero)_entities.GetEntity(heroes[i].EntityId);
                writer.WriteVector2Int32(hero.Transform.Position, Precision);
                writer.WriteVector2Int32(hero.Transform.Direction, Precision);
                if (!full && hero.Movement.PathChangedFrameID != frame)
                {
                    writer.WriteByte(Unchanged);
                    continue;
                }
                var path = hero.Movement.RemainingPath;
                writer.WriteByte((byte)path.Length);
                foreach (var corner in path)
                {
                    writer.WriteVector2Int32(corner, Precision);
                }
            }
            return writer.WrittenSpan.ToArray();
        }

        /// <summary>先读完并校验整帧，失败时保持上一权威状态。空差异不分配。</summary>
        public bool Apply(BattleFrameSnapshot snapshot)
        {
            bool full = snapshot.Type == BattleFrameSnapshotType.Full;
            if (snapshot.Payload.IsEmpty)
            {
                return !full;
            }

            int count = 0;
            try
            {
                var heroes = _battle.GetSystem<BattleInitDataSystem>().Heroes;
                var reader = new BattleReader(snapshot.Payload.Span);
                int mask = reader.ReadUInt16();
                int all = (1 << heroes.Count) - 1;
                if ((mask & ~all) != 0 || (full && mask != all))
                {
                    return false;
                }
                for (int i = 0; i < heroes.Count; ++i)
                {
                    if ((mask & (1 << i)) == 0)
                    {
                        continue;
                    }
                    ref var update = ref _updates[count++];
                    update.Hero = (BattleHero)_entities.GetEntity(heroes[i].EntityId);
                    update.Position = reader.ReadVector2Int32(Precision);
                    update.Direction = reader.ReadVector2Int32(Precision);
                    if (!InMap(update.Position) || update.Direction == FixedVector2.Zero)
                    {
                        return false;
                    }
                    int n = reader.ReadByte();
                    if (!full && n == Unchanged)
                    {
                        update.Path = null;
                        continue;
                    }
                    if (n > MaxCorners || reader.Remaining < n * 8)
                    {
                        return false;
                    }
                    update.Path = n == 0 ? Array.Empty<FixedVector2>() : new FixedVector2[n];
                    for (int j = 0; j < n; ++j)
                    {
                        update.Path[j] = reader.ReadVector2Int32(Precision);
                        if (!InMap(update.Path[j]))
                        {
                            return false;
                        }
                    }
                }
                reader.RequireEnd();
            }
            catch (InvalidDataException)
            {
                return false;
            }

            for (int i = 0; i < count; ++i)
            {
                ref var update = ref _updates[i];
                update.Hero.Transform.SetPosition(update.Position);
                update.Hero.Transform.Direction = update.Direction;
                if (update.Path != null)
                {
                    update.Hero.Movement.SetPath(update.Position, update.Path, snapshot.ServerFrameID);
                }
            }
            return true;
        }
    }
}
