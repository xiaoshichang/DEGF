using System;
using System.IO;
using System.Runtime.Serialization;
using DE.Share.DataFramework;
using FixedNumerics;
using Moba.Battle;

namespace Moba.Share.Data
{
    [Serializable, DataContract]
    [JsonConfig("Projectile", Key = nameof(Id))]
    public sealed partial class ProjectileConfig
    {
        [DataMember(Name = "id", Order = 0, IsRequired = true)] public int Id;
        [DataMember(Name = "name", Order = 1, IsRequired = true)] public string Name;
        [DataMember(Name = "type", Order = 2, IsRequired = true)] public string Type;
        [DataMember(Name = "speed", Order = 3, IsRequired = true)] public double Speed;
        [DataMember(Name = "range", Order = 4, EmitDefaultValue = false)] public double Range;
        [DataMember(Name = "width", Order = 5, EmitDefaultValue = false)] public double Width;
        [DataMember(Name = "bounceRadius", Order = 6, EmitDefaultValue = false)] public double BounceRadius;
        [DataMember(Name = "limit", Order = 7, EmitDefaultValue = false)] public int Limit;
        [DataMember(Name = "presentation", Order = 8, EmitDefaultValue = false)] public PresentationBindings Presentation;

        internal ProjectileDefinition Compile()
        {
            var type = BattleRulesConfig.Parse<ProjectileType>(Type, "projectile.type");
            if (Id <= 0 || string.IsNullOrWhiteSpace(Name) || !AbilityConfig.ValidNumber(Speed) || Speed <= 0 ||
                !AbilityConfig.ValidNumber(Range) || !AbilityConfig.ValidNumber(Width) || !AbilityConfig.ValidNumber(BounceRadius))
            {
                throw new InvalidDataException($"弹道 {Id} 的名称、弹速、射程、宽度或弹射半径无效。");
            }
            if (type == ProjectileType.Tracking)
            {
                if (Range != 0 || Width != 0 || (BounceRadius > 0 ? Limit is < 2 or > BattleSeat.Capacity : Limit != 0))
                {
                    throw new InvalidDataException($"追踪弹 {Id} 不配置射程和宽度。弹射半径与命中上限须一起配置，上限含首个目标。");
                }
            }
            else if (Range <= 0 || (FixedPoint)Width / 2 <= 0 || BounceRadius != 0 || Limit is < 1 or > BattleSeat.Capacity)
            {
                throw new InvalidDataException($"直线弹或回旋弹 {Id} 需要正射程、有效宽度与 1～{BattleSeat.Capacity} 个命中名额，不能弹射。");
            }
            return new ProjectileDefinition(Id, type, (FixedPoint)Speed, (FixedPoint)Range, (FixedPoint)Width, (FixedPoint)BounceRadius, Limit);
        }
    }
}
