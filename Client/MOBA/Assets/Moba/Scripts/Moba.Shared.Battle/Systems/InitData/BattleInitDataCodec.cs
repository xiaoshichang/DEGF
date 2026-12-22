using System;
using System.IO;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>外层 RPC 提供 BattleId。固定十席按顺序编码，席位号与阵营由顺序推导。</summary>
    public static class BattleInitDataCodec
    {
        private const int Precision = 10000;
        private const int HeroBytes = 16 + 4 + 4 + 8 + 8 + 11 * 4;
        private const byte Version = 2;
        public const int MessageBytes = 1 + 8 + 8 + 8 + BattleSeat.Capacity * HeroBytes;

        public static byte[] Encode(BattleInitData data)
        {
            if (data.Heroes.Count != BattleSeat.Capacity)
            {
                throw new InvalidOperationException("A local empty battle cannot be sent.");
            }
            var message = new byte[MessageBytes];
            var writer = new BattleWriter(message);
            writer.WriteByte(Version);
            writer.WriteUInt64(BattleHeroState.SchemaHash);
            writer.WriteUInt64(data.RandomSeed);
            writer.WriteInt64(data.BattleStartTimeUs);
            foreach (var hero in data.Heroes)
            {
                writer.WriteBytes(hero.Seat.AvatarId.ToByteArray());
                writer.WriteInt32(hero.Seat.HeroId);
                writer.WriteUInt32(hero.EntityId.Value);
                writer.WriteVector2Int32(hero.SpawnPosition, Precision);
                writer.WriteVector2Int32(hero.SpawnDirection, Precision);
                var a = hero.Attributes;
                writer.WriteInt32(a.MaxHealth);
                writer.WriteInt32(a.MaxMana);
                writer.WriteInt32(a.AttackDamage);
                writer.WriteInt32(a.AbilityPower);
                writer.WriteInt32(a.Armor);
                writer.WriteInt32(a.MagicResist);
                writer.WriteFixedInt32(a.MoveSpeed, Precision);
                writer.WriteFixedInt32(a.AttackRange, Precision);
                writer.WriteFixedInt32(a.AttackIntervalSeconds, Precision);
                writer.WriteFixedInt32(a.AttackWindupSeconds, Precision);
                writer.WriteFixedInt32(a.CollisionRadius, Precision);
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
            if (reader.ReadByte() != Version || reader.ReadUInt64() != BattleHeroState.SchemaHash)
            {
                return false;
            }
            ulong seed = reader.ReadUInt64();
            long battleStartTimeUs = reader.ReadInt64();
            var heroes = new HeroInitData[BattleSeat.Capacity];
            for (int i = 0; i < heroes.Length; ++i)
            {
                var seat = new BattleSeat(i + 1, new Guid(reader.ReadBytes(16)), reader.ReadInt32());
                var id = new BattleEntityId(reader.ReadUInt32());
                var position = reader.ReadVector2Int32(Precision);
                var direction = reader.ReadVector2Int32(Precision);
                var attributes = new BattleAttributeValues(reader.ReadInt32(), reader.ReadInt32())
                {
                    AttackDamage = reader.ReadInt32(),
                    AbilityPower = reader.ReadInt32(),
                    Armor = reader.ReadInt32(),
                    MagicResist = reader.ReadInt32(),
                    MoveSpeed = reader.ReadFixedInt32(Precision),
                    AttackRange = reader.ReadFixedInt32(Precision),
                    AttackIntervalSeconds = reader.ReadFixedInt32(Precision),
                    AttackWindupSeconds = reader.ReadFixedInt32(Precision),
                    CollisionRadius = reader.ReadFixedInt32(Precision)
                };
                heroes[i] = new HeroInitData(seat, id, position, direction, attributes);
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
