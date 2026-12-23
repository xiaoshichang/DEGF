using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace DE.Share.DataTableSG
{
    [Generator]
    public sealed class JsonConfigGenerator : ISourceGenerator
    {
        public void Initialize(GeneratorInitializationContext context)
        {
        }

        public void Execute(GeneratorExecutionContext context)
        {
            var marker = context.Compilation.GetTypeByMetadataName("DE.Share.DataFramework.JsonConfigAttribute");
            if (marker == null) return;

            var configs = new List<(INamedTypeSymbol Type, string Path, string? Key)>();
            var seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
            foreach (var tree in context.Compilation.SyntaxTrees)
            {
                var model = context.Compilation.GetSemanticModel(tree);
                foreach (var declaration in tree.GetRoot(context.CancellationToken).DescendantNodes().OfType<TypeDeclarationSyntax>())
                {
                    if (declaration.AttributeLists.Count == 0 ||
                        !(model.GetDeclaredSymbol(declaration, context.CancellationToken) is INamedTypeSymbol type) || !seen.Add(type))
                    {
                        continue;
                    }
                    var attribute = type.GetAttributes().FirstOrDefault(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, marker));
                    if (attribute == null) continue;

                    string source = attribute.ConstructorArguments.FirstOrDefault().Value as string ?? string.Empty;
                    bool singleton = false;
                    string? key = null;
                    foreach (var argument in attribute.NamedArguments)
                    {
                        if (argument.Key == "Singleton") singleton = argument.Value.Value is true;
                        if (argument.Key == "Key") key = argument.Value.Value as string ?? string.Empty;
                    }
                    if (singleton && key != null)
                    {
                        Report(context, type, GeneratorDiagnostics.SingletonJsonKey, type.Name);
                        continue;
                    }
                    if (!singleton) key ??= "Id";
                    if (Validate(context, type, source, key)) configs.Add((type, singleton ? source + ".json" : source, key));
                }
            }

            var directories = new HashSet<string>(configs.Where(c => c.Key != null).Select(c => c.Path), StringComparer.OrdinalIgnoreCase);
            foreach (var group in configs.GroupBy(c => c.Path, StringComparer.OrdinalIgnoreCase))
            {
                if (group.Count() > 1)
                {
                    foreach (var config in group)
                    {
                        Report(context, config.Type, GeneratorDiagnostics.DuplicateJsonPath, config.Path);
                    }
                    continue;
                }
                var (type, path, key) = group.Single();
                // 集合会枚举目录下所有 JSON，单例不能混入同一层。
                int slash = path.LastIndexOf('/');
                if (key == null && slash >= 0 && directories.Contains(path.Substring(0, slash)))
                {
                    Report(context, type, GeneratorDiagnostics.SingletonInCollection, path, path.Substring(0, slash));
                    continue;
                }
                string hint = type.ToDisplayString().Replace("@", "") + "Loader.g.cs";
                context.AddSource(hint, SourceText.From(JsonConfigEmitter.Emit(type, path, key), Encoding.UTF8));
            }
        }

        private static bool Validate(GeneratorExecutionContext context, INamedTypeSymbol type, string source, string? key)
        {
            if (type.ContainingType != null || type.Arity != 0 || type.DeclaredAccessibility != Accessibility.Public ||
                !type.IsSealed || type.IsStatic || type.BaseType?.SpecialType != SpecialType.System_Object ||
                type.DeclaringSyntaxReferences.Any(r => !(r.GetSyntax(context.CancellationToken) is ClassDeclarationSyntax c)
                    || !c.Modifiers.Any(SyntaxKind.PartialKeyword)))
            {
                return Report(context, type, GeneratorDiagnostics.InvalidJsonConfig, type.Name);
            }
            if (!RowValidator.IsValidSource(source) || source.Contains("\\") || source.Any(char.IsControl))
            {
                return Report(context, type, GeneratorDiagnostics.InvalidSource, type.Name);
            }
            if (key != null)
            {
                var member = type.GetMembers(key).FirstOrDefault();
                if (member == null || member.IsStatic || member.DeclaredAccessibility != Accessibility.Public ||
                    !IsIntKey(member) || !IsSerialized(type, member))
                {
                    return Report(context, type, GeneratorDiagnostics.InvalidJsonKey, type.Name, key);
                }
            }
            string loader = type.Name + "Loader";
            if (type.ContainingNamespace.GetMembers(loader).Any())
            {
                return Report(context, type, GeneratorDiagnostics.GeneratedConflict, loader);
            }
            if (type.GetMembers(JsonConfigEmitter.ValidateName).Length != 0)
            {
                return Report(context, type, GeneratorDiagnostics.GeneratedConflict, JsonConfigEmitter.ValidateName);
            }
            return true;
        }

        private static bool IsIntKey(ISymbol member) => member switch
        {
            IFieldSymbol f => !f.IsReadOnly && f.Type.SpecialType == SpecialType.System_Int32,
            IPropertySymbol p => !p.IsIndexer && p.GetMethod?.DeclaredAccessibility == Accessibility.Public &&
                p.SetMethod != null && p.Type.SpecialType == SpecialType.System_Int32,
            _ => false
        };

        private static bool IsSerialized(INamedTypeSymbol type, ISymbol member)
        {
            if (type.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Runtime.Serialization.DataContractAttribute"))
            {
                return member.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == JsonConfigEmitter.DataMember);
            }
            return !member.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Runtime.Serialization.IgnoreDataMemberAttribute")
                && (!(member is IPropertySymbol p) || p.SetMethod?.DeclaredAccessibility == Accessibility.Public);
        }

        private static bool Report(GeneratorExecutionContext context, INamedTypeSymbol type, DiagnosticDescriptor rule, params object[] args)
        {
            context.ReportDiagnostic(Diagnostic.Create(rule, type.Locations.FirstOrDefault(), args));
            return false;
        }
    }
}
