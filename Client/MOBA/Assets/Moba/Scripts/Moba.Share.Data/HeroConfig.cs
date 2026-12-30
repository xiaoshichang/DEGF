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
        [DataMember(Name = "attributes", Order = 4, IsRequired = true)] public UnitAttributeConfig Attributes;
        [DataMember(Name = "presentation", Order = 6, IsRequired = true)] public UnitPresentationConfig Presentation;
        [DataMember(Name = "abilities", Order = 7, IsRequired = true)] public UnitAbilityBindingConfig[] Abilities;
    }
}
