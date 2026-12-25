using System;
using System.Runtime.Serialization;
using DE.Share.DataFramework;

namespace Moba.Share.Data
{
    /// <summary>双端共用的英雄静态配置。所有时长以秒为单位，资源路径相对 Unity Assets。</summary>
    [Serializable, DataContract]
    [JsonConfig("Hero", Key = nameof(Id))]
    public sealed partial class HeroConfig
    {
        [DataMember(Name = "id", Order = 0, IsRequired = true)] public int Id;
        [DataMember(Name = "name", Order = 1, IsRequired = true)] public string Name;
        [DataMember(Name = "title", Order = 2, IsRequired = true)] public string Title;
        [DataMember(Name = "role", Order = 3, IsRequired = true)] public string Role;
        [DataMember(Name = "attributes", Order = 4, IsRequired = true)] public HeroAttributeConfig Attributes;
        [DataMember(Name = "basicAttack", Order = 5, IsRequired = true)] public BasicAttackConfig BasicAttack;
        [DataMember(Name = "presentation", Order = 6, IsRequired = true)] public HeroPresentationConfig Presentation;
        [DataMember(Name = "abilities", Order = 7, IsRequired = true)] public HeroAbilityConfig[] Abilities;
    }

    [Serializable, DataContract]
    public sealed class HeroAbilityConfig
    {
        [DataMember(Name = "slot", Order = 0, IsRequired = true)] public string Slot;
        [DataMember(Name = "abilityId", Order = 1, IsRequired = true)] public int AbilityId;
    }

    [Serializable, DataContract]
    public sealed class HeroAttributeConfig
    {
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
    public sealed class BasicAttackConfig
    {
        [DataMember(Name = "type", Order = 0, IsRequired = true)] public string Type;
        [DataMember(Name = "recoverySeconds", Order = 1, IsRequired = true)] public double RecoverySeconds;
        [DataMember(Name = "projectileSpeed", Order = 2, EmitDefaultValue = false)] public double ProjectileSpeed;
    }

    [Serializable, DataContract]
    public sealed class HeroPresentationConfig
    {
        [DataMember(Name = "prefabPath", Order = 0, IsRequired = true)] public string PrefabPath;
        [DataMember(Name = "iconPath", Order = 1, IsRequired = true)] public string IconPath;
    }
}
