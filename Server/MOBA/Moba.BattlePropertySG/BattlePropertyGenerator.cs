using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Moba.BattlePropertySG
{
    /// <summary>只分析 MOBA 的固定英雄布局。字段路径与容器元素均从封闭类型的符号展开。</summary>
    [Generator]
    public sealed partial class BattlePropertyGenerator : ISourceGenerator
    {
        private const string Marker = "Moba.Battle.BattlePropertyAttribute";
        private static readonly DiagnosticDescriptor Invalid = new DiagnosticDescriptor("MBP001", "Invalid battle property",
            "{0}", "Moba.Battle", DiagnosticSeverity.Error, true);

        public void Initialize(GeneratorInitializationContext context) { }

        public void Execute(GeneratorExecutionContext context)
        {
            if (context.Compilation.AssemblyName != "Moba.Shared.Battle")
            {
                return;
            }
            var hero = context.Compilation.GetTypeByMetadataName("Moba.Battle.BattleHero");
            if (hero == null)
            {
                return;
            }
            try
            {
                var layout = new Layout();
                layout.Collect(hero);
                if (context.Compilation.GetTypeByMetadataName("Moba.Battle.BattleWorldSource") is INamedTypeSymbol world)
                {
                    layout.CollectWorld(world);
                }
                layout.MaxBytes = Measure(context.Compilation, layout, hero);
                context.AddSource("BattleProperties.g.cs", SourceText.From(Emit(layout), Encoding.UTF8));
            }
            catch (InvalidProperty error)
            {
                context.ReportDiagnostic(Diagnostic.Create(Invalid, error.Member.Locations.FirstOrDefault(), error.Message));
            }
        }

        private sealed class InvalidProperty : Exception
        {
            internal readonly ISymbol Member;
            internal InvalidProperty(ISymbol member, string message) : base(member + ": " + message) => Member = member;
        }

        private static string TypeName(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        private static ITypeSymbol TypeOf(ISymbol member) => member is IFieldSymbol field ? field.Type : ((IPropertySymbol)member).Type;
        private static AttributeData? Mark(ISymbol symbol) =>
            symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == Marker);

        private static IEnumerable<ISymbol> Members(ITypeSymbol owner) =>
            owner.GetMembers().Where(m => m is IPropertySymbol or IFieldSymbol).OrderBy(m => m.Name, StringComparer.Ordinal);

        private static bool IsComponent(ITypeSymbol type)
        {
            for (var b = type.BaseType; b != null; b = b.BaseType)
            {
                if (b.ToDisplayString() == "Moba.Battle.BattleEntityComponent")
                {
                    return true;
                }
            }
            return false;
        }

        private sealed class Group
        {
            internal readonly string Name;
            internal readonly string Values;
            internal readonly ITypeSymbol Type;
            internal readonly List<Leaf> Fields = new List<Leaf>();
            internal Group(string name, string values, ITypeSymbol type) => (Name, Values, Type) = (name, values, type);
        }

        private sealed class Leaf
        {
            internal readonly ISymbol[] Path;
            internal readonly ITypeSymbol Type;
            internal readonly string Codec;
            internal readonly Group? Element;
            internal readonly int Limit;
            internal readonly string Key;
            internal string Name = "";
            internal string Route => string.Join(".", Path.Select(p => p.Name));
            internal Leaf(List<ISymbol> path, ITypeSymbol type, string codec, Group? element = null, int limit = 0, string key = "")
            {
                Path = path.ToArray();
                Type = type;
                Codec = codec;
                Element = element;
                Limit = limit;
                Key = key;
            }
            internal string Storage => Element == null ? TypeName(Type) :
                $"Battle{Codec}Snapshot<{Key}{TypeName(Element.Type)}, {Element.Values}>";
        }

        private static string? Scalar(ITypeSymbol type)
        {
            if (type is INamedTypeSymbol { EnumUnderlyingType: { } underlying })
            {
                return Scalar(underlying);
            }
            return type.SpecialType switch
            {
                SpecialType.System_Boolean => "Bool",
                SpecialType.System_Byte => "Byte",
                SpecialType.System_SByte => "SByte",
                SpecialType.System_Int16 => "Int16",
                SpecialType.System_UInt16 => "UInt16",
                SpecialType.System_Int32 => "Int32",
                SpecialType.System_UInt32 => "UInt32",
                SpecialType.System_Int64 => "Int64",
                SpecialType.System_UInt64 => "UInt64",
                _ => type.ToDisplayString() switch
                {
                    "FixedNumerics.FixedPoint" => "FixedInt32",
                    "FixedNumerics.FixedVector2" => "Vector2Int32",
                    _ => null
                }
            };
        }

        private sealed class Layout
        {
            internal readonly List<Group> Components = new List<Group>();
            internal readonly List<Group> Elements = new List<Group>();
            internal readonly List<ISymbol> Setters = new List<ISymbol>();
            internal int MaxBytes;
            internal Group? World;

            // 动态实体集合全局采集一次，沿用结构体字段编解码与有序字典差异。
            internal void CollectWorld(INamedTypeSymbol source)
            {
                var group = new Group("World", "BattleWorldState", source);
                foreach (var field in Members(source).Where(f => Mark(f) != null))
                {
                    Visit(group, field, false, false);
                }
                Finish(group);
                World = group;
            }
            internal readonly StringBuilder Schema = new StringBuilder("MOBA/2;fixed=10000;mask=1;collections=1;init=2;");
            private readonly List<ISymbol> _path = new List<ISymbol>();
            private readonly HashSet<ISymbol> _stack = new HashSet<ISymbol>(SymbolEqualityComparer.Default);

            // 战斗组件可以声明在 BattleUnit 上，按成员名合并排序，避免继承层级改变字段顺序。
            private static IEnumerable<ISymbol> EntityMembers(INamedTypeSymbol type)
            {
                for (INamedTypeSymbol? current = type; current != null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
                {
                    foreach (var member in Members(current))
                    {
                        yield return member;
                    }
                }
            }

            internal void Collect(INamedTypeSymbol hero)
            {
                foreach (var member in EntityMembers(hero).OrderBy(m => m.Name, StringComparer.Ordinal))
                {
                    if (Mark(member) != null)
                    {
                        if (Flag(member) != 0)
                        {
                            throw new InvalidProperty(member, "Dynamic hero properties belong to a component.");
                        }
                        Schema.Append($"Initial:{member.Name}:{TypeName(TypeOf(member))};");
                    }
                    if (member is not IPropertySymbol p || p.IsStatic || !IsComponent(p.Type))
                    {
                        continue;
                    }
                    var name = p.Type.Name;
                    Schema.Append($"{p.Name}:{TypeName(p.Type)};");
                    var values = (name.EndsWith("Component", StringComparison.Ordinal) ? name.Substring(0, name.Length - 9) : name) + "Values";
                    var group = new Group(p.Name, values, p.Type);
                    foreach (var field in Members(p.Type).Where(f => Mark(f) != null))
                    {
                        int flag = Flag(field);
                        if (flag != 0 && flag != 1)
                        {
                            throw new InvalidProperty(field, "Specify Initial or Sync on the component.");
                        }
                        Visit(group, field, flag == 0, false);
                    }
                    if (group.Fields.Count == 0)
                    {
                        continue;
                    }
                    if (Components.Any(g => g.Values == values))
                    {
                        throw new InvalidProperty(p, "Duplicate component snapshot type " + values);
                    }
                    Finish(group);
                    Components.Add(group);
                }
            }

            private static int Flag(ISymbol field) => (int)(Mark(field)!.ConstructorArguments[0].Value ?? -1);

            private void Visit(Group group, ISymbol field, bool initial, bool element)
            {
                var access = field is IPropertySymbol property ? property.GetMethod?.DeclaredAccessibility : field.DeclaredAccessibility;
                if (field.IsStatic || field is IPropertySymbol { IsIndexer: true } || access is not (Accessibility.Public or Accessibility.Internal))
                {
                    throw new InvalidProperty(field, "Expected a readable instance field or property.");
                }
                if (_path.Count > 0 && Flag(field) != 2)
                {
                    throw new InvalidProperty(field, "Use [BattleProperty] without a policy on nested members.");
                }
                var type = TypeOf(field);
                int limit = (int)(Mark(field)!.NamedArguments.FirstOrDefault(p => p.Key == "MaxCount").Value.Value ?? 0);
                _path.Add(field);
                Schema.Append($"{group.Name}.{string.Join(".", _path.Select(m => m.Name))}:{TypeName(type)}:{Flag(field)}:{limit};");
                if (type is INamedTypeSymbol container && container.ContainingNamespace.ToDisplayString() == "System.Collections.Generic"
                    && container.MetadataName is "List`1" or "Dictionary`2")
                {
                    if (element || initial || limit < 1)
                    {
                        throw new InvalidProperty(field, "A Sync collection requires a positive MaxCount and cannot nest collections.");
                    }
                    Collection(group, container, limit);
                }
                else
                {
                    if (limit != 0)
                    {
                        throw new InvalidProperty(field, "MaxCount is only valid for collections.");
                    }
                    if (!initial && type.IsValueType)
                    {
                        RequireWrite(field);
                    }
                    Expand(group, type, initial, element, field);
                }
                _path.RemoveAt(_path.Count - 1);
            }

            private void Expand(Group group, ITypeSymbol type, bool initial, bool element, ISymbol origin)
            {
                string? codec = Scalar(type);
                if (codec != null)
                {
                    Schema.Append(codec + ";");
                    if (type.TypeKind == TypeKind.Enum)
                    {
                        var constants = Members(type).OfType<IFieldSymbol>().Where(f => f.HasConstantValue).ToArray();
                        if (constants.Length == 0)
                        {
                            throw new InvalidProperty(origin, "Enum requires declared constants.");
                        }
                        foreach (var constant in constants)
                        {
                            Schema.Append($"{constant.Name}={constant.ConstantValue};");
                        }
                    }
                    if (!initial)
                    {
                        group.Fields.Add(new Leaf(_path, type, codec));
                    }
                    return;
                }
                if (type is not INamedTypeSymbol named || type.TypeKind is not (TypeKind.Class or TypeKind.Struct)
                    || (element && type.IsReferenceType) || !_stack.Add(named.OriginalDefinition))
                {
                    throw new InvalidProperty(origin, "Unsupported or recursive snapshot type " + type);
                }
                var marked = Members(type).Where(m => Mark(m) != null).ToArray();
                if (marked.Length == 0)
                {
                    throw new InvalidProperty(origin, "No marked fields or codec for " + type);
                }
                foreach (var member in marked)
                {
                    Visit(group, member, initial, element);
                }
                _stack.Remove(named.OriginalDefinition);
            }

            private void Collection(Group owner, INamedTypeSymbol type, int limit)
            {
                var args = type.TypeArguments;
                string key = "";
                if (args.Length == 2)
                {
                    if (args[0].TypeKind == TypeKind.Enum || Scalar(args[0]) is not ("Int32" or "UInt32" or "Int64" or "UInt64"))
                    {
                        throw new InvalidProperty(_path.Last(), "Dictionary keys must be int, uint, long or ulong.");
                    }
                    key = TypeName(args[0]) + ", " + Scalar(args[0]) + "Key, ";
                }
                var path = new List<ISymbol>(_path);
                var element = new Group(owner.Name + "." + string.Join(".", path.Select(m => m.Name)),
                    "BattleElement" + Elements.Count, args[args.Length - 1]);
                _path.Clear();
                Expand(element, element.Type, false, true, path.Last());
                Finish(element);
                Elements.Add(element);
                _path.AddRange(path);
                owner.Fields.Add(new Leaf(path, type, args.Length == 1 ? "List" : "Map", element, limit, key));
            }

            private void RequireWrite(ISymbol member)
            {
                if (member is IFieldSymbol { IsReadOnly: true } || member is IPropertySymbol { SetMethod: null }
                    || member is IPropertySymbol { SetMethod: { IsInitOnly: true } })
                {
                    throw new InvalidProperty(member, "A snapshot value must be writable.");
                }
                if (member is not IPropertySymbol p || p.SetMethod!.DeclaredAccessibility is Accessibility.Internal or Accessibility.Public)
                {
                    return;
                }
                var definition = p.OriginalDefinition;
                var owner = definition.ContainingType;
                if (owner.ContainingType != null || !owner.DeclaringSyntaxReferences.Any(d =>
                    d.GetSyntax() is TypeDeclarationSyntax syntax && syntax.Modifiers.Any(SyntaxKind.PartialKeyword)))
                {
                    throw new InvalidProperty(member, "A private setter requires a top-level partial type.");
                }
                if (!Setters.Contains(definition, SymbolEqualityComparer.Default))
                {
                    Setters.Add(definition);
                }
            }

            private void Finish(Group group)
            {
                group.Fields.Sort((a, b) => StringComparer.Ordinal.Compare(a.Route, b.Route));
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var leaf in group.Fields)
                {
                    // 单叶包装类型保留根属性名，多叶结构按路径展开。
                    string name = leaf.Path.Length == 0 ? "Value" : leaf.Path[0].Name;
                    if (leaf.Path.Length > 1 && group.Fields.Count(f => f.Path[0].Name == name) > 1)
                    {
                        name = leaf.Route.Replace('.', '_');
                    }
                    if (!names.Add(name))
                    {
                        throw new InvalidProperty(leaf.Path[0], "Duplicate snapshot member " + name);
                    }
                    leaf.Name = name;
                    Schema.Append($"{group.Name}:{leaf.Route}:{leaf.Codec};");
                }
            }
        }
    }
}
