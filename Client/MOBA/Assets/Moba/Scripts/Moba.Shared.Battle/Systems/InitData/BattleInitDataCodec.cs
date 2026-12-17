using System;
using System.IO;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>外层 RPC 提供 BattleId。固定十席按顺序编码，席位号与阵营由顺序推导。</summary>
    public static class BattleInitDataCodec
    {
        private const int Precision = 10000;
        private const int HeroBytes = 16 + 4 + 4 + 8 + 8 + 4;
        public const int MessageBytes = 8 + 8 + BattleSeat.Capacity * HeroBytes;

        public static byte[] Encode(BattleInitData data)
        {
            if (data.Heroes.Count != BattleSeat.Capacity)
            {
                throw new InvalidOperationException("A local empty battle cannot be sent.");
            }
            var message = new byte[MessageBytes];
            var writer = new BattleWriter(message);
            writer.WriteUInt64(data.RandomSeed);
            writer.WriteInt64(data.BattleStartTimeUs);
            foreach (var hero in data.Heroes)
            {
                writer.WriteBytes(hero.Seat.AvatarId.ToByteArray());
                writer.WriteInt32(hero.Seat.HeroId);
                writer.WriteUInt32(hero.EntityId.Value);
                writer.WriteVector2Int32(hero.SpawnPosition, Precision);
                writer.WriteVector2Int32(hero.SpawnDirection, Precision);
                writer.WriteFixedInt32(hero.CollisionRadius, Precision);
            }
            return message;
        }

        public static bool TryDecode(Guid battleId, ReadOnlySpan<byte> message, out BattleInitData data)
        {
            data = null;
            if (battleId == Guid.Empty || message.Length != MessageBytes)
            {
                return false;
            }

            var reader = new BattleReader(message);
            ulong seed = reader.ReadUInt64();
            long battleStartTimeUs = reader.ReadInt64();
            var heroes = new HeroInitData[BattleSeat.Capacity];
            for (int i = 0; i < heroes.Length; ++i)
            {
                var seat = new BattleSeat(i + 1, new Guid(reader.ReadBytes(16)), reader.ReadInt32());
                var id = new BattleEntityId(reader.ReadUInt32());
                heroes[i] = new HeroInitData(seat, id, reader.ReadVector2Int32(Precision),
                    reader.ReadVector2Int32(Precision), reader.ReadFixedInt32(Precision));
            }
            try
            {
                data = new BattleInitData(battleId, seed, battleStartTimeUs, heroes);
                return true;
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }
    }
}
