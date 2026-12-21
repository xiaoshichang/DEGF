using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>独立的属性值副本。开局数据提供基础值，快照提供已结算的有效值。</summary>
    public struct BattleAttributeValues
    {
        public int Health { get; internal set; }
        public int MaxHealth { get; internal set; }
        public int Mana { get; internal set; }
        public int MaxMana { get; internal set; }
        public int AttackDamage { get; internal set; }
        public int AbilityPower { get; internal set; }
        public int Armor { get; internal set; }
        public int MagicResist { get; internal set; }
        public FixedPoint MoveSpeed { get; internal set; }
        public FixedPoint AttackRange { get; internal set; }
        public FixedPoint AttackIntervalSeconds { get; internal set; }
        public FixedPoint AttackWindupSeconds { get; internal set; }
        public FixedPoint CollisionRadius { get; internal set; }
        public FixedPoint AttackSpeedBonus { get; internal set; }
        public FixedPoint Tenacity { get; internal set; }
        public FixedPoint HealingReceivedMultiplier { get; internal set; }

        // 开局只传两个上限，双端由同一入口建立满血、满蓝的初值。
        internal BattleAttributeValues(int maxHealth, int maxMana) : this()
        {
            Health = MaxHealth = maxHealth;
            Mana = MaxMana = maxMana;
            HealingReceivedMultiplier = FixedPoint.One;
        }

        // 配置小数只在入局时转换一次，按开局协议的万分位精度取整。
        private static FixedPoint Quantize(double value) =>
            FixedPoint.FromRatio(checked((int)Math.Round((decimal)value * 10000, MidpointRounding.AwayFromZero)), 10000);

        public static BattleAttributeValues FromConfig(int maxHealth, int maxMana, int attackDamage, int abilityPower, int armor, int magicResist,
            double moveSpeed, double attackRange, double attackIntervalSeconds, double attackWindupSeconds, double collisionRadius)
        {
            return new BattleAttributeValues(maxHealth, maxMana)
            {
                AttackDamage = attackDamage,
                AbilityPower = abilityPower,
                Armor = armor,
                MagicResist = magicResist,
                MoveSpeed = Quantize(moveSpeed),
                AttackRange = Quantize(attackRange),
                AttackIntervalSeconds = Quantize(attackIntervalSeconds),
                AttackWindupSeconds = Quantize(attackWindupSeconds),
                CollisionRadius = Quantize(collisionRadius)
            };
        }

        internal bool IsValidBase => MaxHealth > 0 && MaxMana > 0 && AttackDamage >= 0 && AbilityPower >= 0 && Armor >= 0 && MagicResist >= 0
            && MoveSpeed > 0 && AttackRange > 0 && AttackIntervalSeconds > 0 && AttackWindupSeconds >= 0 && AttackWindupSeconds <= AttackIntervalSeconds
            && CollisionRadius > 0 && CollisionRadius < 1 && AttackSpeedBonus == 0 && Tenacity == 0 && HealingReceivedMultiplier == 1;

        internal bool TryUpdateAttackInterval(in BattleAttributeValues basis)
        {
            if (AttackSpeedBonus <= -1 || AttackSpeedBonus.Raw > int.MaxValue)
            {
                return false;
            }
            AttackIntervalSeconds = basis.AttackIntervalSeconds / (1 + AttackSpeedBonus);
            return AttackIntervalSeconds > 0;
        }
    }
}
