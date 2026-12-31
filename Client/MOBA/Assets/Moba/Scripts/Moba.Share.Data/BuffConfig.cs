using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using DE.Share.DataFramework;
using Moba.Battle;

namespace Moba.Share.Data
{
    /// <summary>独立效果定义。技能和其他 Buff 按 ID 引用，实例只向声明的参数写入创建时快照。</summary>
    [Serializable, DataContract]
    [JsonConfig("Buff", Key = nameof(Id))]
    public sealed partial class BuffConfig
    {
        [DataMember(Name = "id", Order = 0, IsRequired = true)] public int Id;
        [DataMember(Name = "name", Order = 1, IsRequired = true)] public string Name;
        [DataMember(Name = "duration", Order = 2, EmitDefaultValue = false)] public double Duration;
        [DataMember(Name = "tags", Order = 4, EmitDefaultValue = false)] public string[] Tags;
        [DataMember(Name = "mergeSameSource", Order = 5, EmitDefaultValue = false)] public bool MergeSameSource;
        [DataMember(Name = "tickInterval", Order = 6, EmitDefaultValue = false)] public double TickInterval;
        [DataMember(Name = "graph", Order = 7, EmitDefaultValue = false)] public BuffGraphConfig Graph;
        [DataMember(Name = "presentation", Order = 8, EmitDefaultValue = false)] public PresentationBindings Presentation;
        [DataMember(Name = "maxStacks", Order = 9, EmitDefaultValue = false)] public int MaxStacks;
        [DataMember(Name = "tickCount", Order = 10, EmitDefaultValue = false)] public int TickCount;
        [DataMember(Name = "passive", Order = 11, EmitDefaultValue = false)] public bool Passive;

        partial void ValidateConfig()
        {
            if (Id <= 0 || string.IsNullOrWhiteSpace(Name) || !AbilityConfig.ValidNumber(Duration) ||
                (Passive ? Duration != 0 || TickCount != 0 || TickInterval != 0 : TickCount > 0 ? Duration != 0 || TickInterval == 0 : Duration == 0) || TickCount < 0 ||
                MaxStacks < 0 || MaxStacks > 1 && !MergeSameSource ||
                !AbilityConfig.ValidNumber(TickInterval))
            {
                throw new InvalidDataException("Buff 需要正整数 ID、名称、持续时间或周期次数。叠层需要同源合并，时间最多四位小数。");
            }
        }

        /// <summary>按依赖顺序编译。所有创建节点共用同一份定义，包括推行撞墙后创建的眩晕。</summary>
        public static Dictionary<int, BuffGraphDefinition> CompileAll(IReadOnlyDictionary<int, BuffConfig> configs)
        {
            var result = new Dictionary<int, BuffGraphDefinition>();
            var visiting = new HashSet<int>();
            BuffGraphDefinition Resolve(int id)
            {
                if (result.TryGetValue(id, out var definition))
                {
                    return definition;
                }
                if (!configs.TryGetValue(id, out var config))
                {
                    throw new InvalidDataException($"找不到 Buff {id}。");
                }
                if (!visiting.Add(id))
                {
                    throw new InvalidDataException($"Buff {id} 存在循环引用。");
                }
                try
                {
                    definition = (config.Graph ?? new BuffGraphConfig()).Build(config, Resolve);
                }
                catch (InvalidDataException ex)
                {
                    throw new InvalidDataException($"Buff {id}「{config.Name}」的配置无效。{ex.Message}", ex);
                }
                visiting.Remove(id);
                result.Add(id, definition);
                return definition;
            }
            foreach (int id in configs.Keys)
            {
                Resolve(id);
            }
            return result;
        }
    }
}
