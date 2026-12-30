using System;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Moba.BattlePropertySG
{
    public sealed partial class BattlePropertyGenerator
    {
        // 计算所有席位的同步字段同时变化及容器全部替换时的载荷上界。
        private static int Measure(Compilation compilation, Layout layout, ISymbol hero)
        {
            int Constant(string owner, string name)
            {
                var type = compilation.GetTypeByMetadataName("Moba.Battle." + owner);
                if (type?.GetMembers(name).FirstOrDefault() is IFieldSymbol { ConstantValue: int value })
                {
                    return value;
                }
                throw new InvalidProperty(hero, $"Missing wire constant {owner}.{name}.");
            }

            int seats = Constant("BattleSeat", "Capacity");
            int budget = Constant("BattleMessageLimits", "MaxStatePayloadBytes");
            int events = Constant("BattleMessageLimits", "MaxEventBytes");
            layout.Schema.Append($"seats={seats};events=1:{events};");
            long perHero = MaskBytes(layout.Components.Count);
            foreach (var group in layout.Components)
            {
                perHero += MaskBytes(group.Fields.Count);
                foreach (var field in group.Fields)
                {
                    if (field.Limit > budget)
                    {
                        throw new InvalidProperty(field.Path[0], $"MaxCount exceeds the snapshot budget of {budget} bytes.");
                    }
                    perHero += FieldBytes(field);
                    if (2 + seats * perHero + events > budget)
                    {
                        throw new InvalidProperty(field.Path[0], $"Snapshot exceeds {budget} payload bytes across {seats} seats.");
                    }
                }
            }
            long total = 2 + seats * perHero + events;
            if (layout.World != null)
            {
                total += MaskBytes(layout.World.Fields.Count) + layout.World.Fields.Sum(FieldBytes);
                if (total > budget)
                {
                    throw new InvalidProperty(hero, $"Battle snapshot requires {total} bytes, budget is {budget}.");
                }
            }
            return (int)total;
        }

        private static long FieldBytes(Leaf field)
        {
            if (field.Element == null)
            {
                return field.Codec switch
                {
                    "Bool" or "Byte" or "SByte" => 1,
                    "Int16" or "UInt16" => 2,
                    "Int32" or "UInt32" or "FixedInt32" => 4,
                    "Int64" or "UInt64" or "Vector2Int32" => 8,
                    _ => throw new InvalidProperty(field.Type, "Missing snapshot width.")
                };
            }
            long values = field.Element.Fields.Sum(FieldBytes);
            long update = values + MaskBytes(field.Element.Fields.Count);
            int limit = field.Limit;
            if (field.Codec == "List")
            {
                return 2 * VarBytes(limit) + limit * (VarBytes(limit - 1) + update);
            }
            // 一个更新或一对删除与新增。删除旧 Key 的开销不可遗漏。
            var key = ((INamedTypeSymbol)field.Type).TypeArguments[0];
            int header = Scalar(key) is "Int64" or "UInt64" ? 9 : 5;
            return VarBytes(limit * 2) + limit * Math.Max(header + update, 2 * header + values);
        }

        private static int VarBytes(int count) => count < 128 ? 1 : count < 16384 ? 2 : 3;

        private static int MaskBytes(int count)
        {
            if (count <= 1)
            {
                return 0;
            }
            int tail = count % 64;
            return count / 64 * 8 + (tail == 0 ? 0 : tail <= 8 ? 1 : tail <= 16 ? 2 : tail <= 32 ? 4 : 8);
        }
    }
}
