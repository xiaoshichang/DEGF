#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace Moba.Tags
{
    // Unity 编辑器和源生成器共用，运行时只读取生成结果。
    [DataContract]
    internal sealed class BattleTagDictionary
    {
        [DataContract]
        internal sealed class Entry
        {
            [DataMember(Name = "name", IsRequired = true, Order = 0)] public string Name = null;
            [DataMember(Name = "displayName", EmitDefaultValue = false, Order = 1)] public string DisplayName = null;
            [DataMember(Name = "description", IsRequired = true, Order = 2)] public string Description = null;
            [DataMember(Name = "children", EmitDefaultValue = false, Order = 3)] public Entry[] Children = null;

            internal string Title => string.IsNullOrWhiteSpace(DisplayName) ? Name : DisplayName;
        }

        [DataMember(Name = "tags", IsRequired = true)] public Entry[] Tags = null;

        internal static BattleTagDictionary Read(string json)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            return (BattleTagDictionary)new DataContractJsonSerializer(typeof(BattleTagDictionary)).ReadObject(stream)
                ?? throw new InvalidDataException("标签词典不能为空。");
        }

        internal sealed class Node
        {
            internal string Name;
            internal ushort Id, Parent, Last;
            internal Entry Definition;
        }

        // 每层按名称排序后深度优先编号，保证兄弟节点的书写顺序不影响匹配区间。
        internal Node[] Build(bool draft = false)
        {
            if (Tags == null || Tags.Length == 0)
            {
                throw new InvalidDataException("至少需要一个根标签。");
            }
            var nodes = new List<Node>();
            Visit(Tags, null);
            return nodes.ToArray();

            void Visit(Entry[] entries, Node parent)
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in entries.OrderBy(t => t?.Name, StringComparer.Ordinal))
                {
                    string name = entry?.Name;
                    string path = parent == null ? name : parent.Name + "." + name;
                    if (name == null || !Regex.IsMatch(name, @"\A[A-Z][A-Za-z0-9]*\z"))
                    {
                        throw new InvalidDataException($"节点 '{path}' 名称无效。只填本级名称，以大写英文字母开头，仅含英文字母和数字。");
                    }
                    if (path == "BattleTags")
                    {
                        throw new InvalidDataException("根节点不能使用保留名 BattleTags。");
                    }
                    if (!names.Add(name))
                    {
                        throw new InvalidDataException($"同级标签 '{path}' 重复或存在大小写冲突。");
                    }
                    if (!draft && string.IsNullOrWhiteSpace(entry.Description))
                    {
                        throw new InvalidDataException($"{path} 缺少说明。");
                    }
                    if (nodes.Count == ushort.MaxValue)
                    {
                        throw new InvalidDataException("标签总数（含父节点）超过 65535。");
                    }
                    var node = new Node
                    {
                        Name = path,
                        Definition = entry,
                        Id = (ushort)(nodes.Count + 1),
                        Parent = parent?.Id ?? 0
                    };
                    nodes.Add(node);
                    if (entry.Children != null)
                    {
                        Visit(entry.Children, node);
                    }
                    node.Last = (ushort)nodes.Count;
                }
            }
        }
    }
}
