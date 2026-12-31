using System;
using System.IO;
using System.Runtime.Serialization;
using DE.Share.DataFramework;
using FixedNumerics;
using Moba.Battle;

namespace Moba.Share.Data
{
    [Serializable, DataContract]
    [JsonConfig("Area", Key = nameof(Id))]
    public sealed partial class AreaConfig
    {
        [DataMember(Name = "id", Order = 0, IsRequired = true)] public int Id;
        [DataMember(Name = "name", Order = 1, IsRequired = true)] public string Name;
        [DataMember(Name = "radius", Order = 2, IsRequired = true)] public double Radius;
        [DataMember(Name = "duration", Order = 3, IsRequired = true)] public double Duration;
        [DataMember(Name = "presentation", Order = 4, EmitDefaultValue = false)] public PresentationBindings Presentation;

        [DataMember(Name = "activationDelay", Order = 5, EmitDefaultValue = false)] public double ActivationDelay;
        [DataMember(Name = "destroyOnEnter", Order = 6, EmitDefaultValue = false)] public bool DestroyOnEnter;
        [DataMember(Name = "maxCount", Order = 7, EmitDefaultValue = false)] public int MaxCount;
        [DataMember(Name = "allyOnly", Order = 8, EmitDefaultValue = false)] public bool AllyOnly;

        internal AreaDefinition Compile()
        {
            if (Id <= 0 || string.IsNullOrWhiteSpace(Name) || !AbilityConfig.ValidNumber(Radius) || Radius <= 0 ||
                !AbilityConfig.ValidNumber(Duration) || Duration <= 0)
            {
                throw new InvalidDataException($"区域 {Id} 需要名称、正半径和正持续时间。");
            }
            if (!AbilityConfig.ValidNumber(ActivationDelay) || ActivationDelay >= Duration || MaxCount < 0 ||
                MaxCount > AreaDefinition.MaxPerUnit)
            {
                throw new InvalidDataException($"区域 {Id} 的生效延迟必须小于持续时间，数量上限为 0～{AreaDefinition.MaxPerUnit}。");
            }
            return new AreaDefinition(Id, (FixedPoint)Radius, (FixedPoint)Duration, (FixedPoint)ActivationDelay, DestroyOnEnter, MaxCount);
        }
    }
}
