using FixedNumerics;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>固定值沿用开局定义，速度沿用移动状态，普攻间隔由攻速推导。客户端只接收结算结果。</summary>
    internal static class BattleAttributeCodec
    {
        private const int Precision = 10000;
        internal const int MaxStateBytes = 1 + 9 * 4;

        internal static void WriteState(ref BattleWriter writer, in BattleAttributeValues values, bool full, bool changed)
        {
            if (!full)
            {
                writer.WriteBool(changed);
                if (!changed)
                {
                    return;
                }
            }
            writer.WriteInt32(values.Health);
            writer.WriteInt32(values.Mana);
            writer.WriteInt32(values.MaxHealth);
            writer.WriteInt32(values.AttackDamage);
            writer.WriteInt32(values.Armor);
            writer.WriteInt32(values.MagicResist);
            writer.WriteFixedInt32(values.AttackSpeedBonus, Precision);
            writer.WriteFixedInt32(values.Tenacity, Precision);
            writer.WriteFixedInt32(values.HealingReceivedMultiplier, Precision);
        }

        internal static bool TryReadState(ref BattleReader reader, bool full, in BattleAttributeValues basis, in BattleAttributeValues previous,
            FixedPoint speed, out BattleAttributeValues values)
        {
            if (!full && !reader.ReadBool())
            {
                values = previous;
                return values.MoveSpeed == speed;
            }
            values = basis;
            values.MoveSpeed = speed;
            values.Health = reader.ReadInt32();
            values.Mana = reader.ReadInt32();
            values.MaxHealth = reader.ReadInt32();
            values.AttackDamage = reader.ReadInt32();
            values.Armor = reader.ReadInt32();
            values.MagicResist = reader.ReadInt32();
            values.AttackSpeedBonus = reader.ReadFixedInt32(Precision);
            values.Tenacity = reader.ReadFixedInt32(Precision);
            values.HealingReceivedMultiplier = reader.ReadFixedInt32(Precision);
            return values.MaxHealth > 0 && values.Health >= 0 && values.Health <= values.MaxHealth && values.Mana >= 0 && values.Mana <= values.MaxMana
                && values.AttackDamage >= 0 && values.Armor >= 0 && values.MagicResist >= 0 && values.Tenacity >= 0 && values.Tenacity <= 1
                && values.HealingReceivedMultiplier >= 0 && values.HealingReceivedMultiplier <= 1 && values.TryUpdateAttackInterval(basis);
        }
    }
}
