using System;
using Moba.Battle;
using System.Runtime.Serialization;

namespace Moba.Share.Data
{
    [Serializable, DataContract]
    public sealed class UnitAbilityBindingConfig
    {
        [DataMember(Name = "slot", Order = 0, IsRequired = true)] public string Slot;
        [DataMember(Name = "abilityId", Order = 1, IsRequired = true)] public int AbilityId;
    }

    [Serializable, DataContract]
    public sealed class UnitAttributeConfig
    {
        internal BattleEntityAttributeValues Compile() =>
            BattleEntityAttributeValues.FromConfig(MaxHealth, MaxMana, AttackDamage, AbilityPower, Armor, MagicResist,
                MoveSpeed, AttackRange, AttackIntervalSeconds, AttackWindupSeconds, CollisionRadius);

        [DataMember(Name = "maxHealth", Order = 0, IsRequired = true)] public int MaxHealth;
        [DataMember(Name = "maxMana", Order = 1, IsRequired = true)] public int MaxMana;
        [DataMember(Name = "attackDamage", Order = 2, IsRequired = true)] public int AttackDamage;
        [DataMember(Name = "abilityPower", Order = 3, IsRequired = true)] public int AbilityPower;
        [DataMember(Name = "armor", Order = 4, IsRequired = true)] public int Armor;
        [DataMember(Name = "magicResist", Order = 5, IsRequired = true)] public int MagicResist;
        [DataMember(Name = "moveSpeed", Order = 6, IsRequired = true)] public double MoveSpeed;
        [DataMember(Name = "attackRange", Order = 7, IsRequired = true)] public double AttackRange;
        [DataMember(Name = "attackIntervalSeconds", Order = 8, IsRequired = true)] public double AttackIntervalSeconds;
        [DataMember(Name = "attackWindupSeconds", Order = 9, IsRequired = true)] public double AttackWindupSeconds;
        [DataMember(Name = "collisionRadius", Order = 10, IsRequired = true)] public double CollisionRadius;
        [DataMember(Name = "pathingRadius", Order = 11, IsRequired = true)] public double PathingRadius;
    }

    [Serializable, DataContract]
    public sealed class UnitPresentationConfig
    {
        [DataMember(Name = "prefabPath", Order = 0, IsRequired = true)] public string PrefabPath;
        [DataMember(Name = "iconPath", Order = 1, EmitDefaultValue = false)] public string IconPath;
        [DataMember(Name = "modelScale", Order = 2, EmitDefaultValue = false)] public double ModelScale;
    }
}
