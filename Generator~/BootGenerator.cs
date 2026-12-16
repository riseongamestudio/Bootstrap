using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace RiseOn.Bootstrap.Generator {
    [Generator]
    public sealed class BootGenerator : ISourceGenerator {
        private static readonly DiagnosticDescriptor invalid = new("BOOT001", "Invalid boot registration", "{0}", "Bootstrap", DiagnosticSeverity.Error, true);
        public void Initialize(GeneratorInitializationContext context) { }
        public void Execute(GeneratorExecutionContext context) {
            var compilation = context.Compilation;
            var bootStep = compilation.GetTypeByMetadataName("RiseOn.Bootstrap.BootStep");
            if (bootStep == null) return;
            var bootDeclaration = compilation.GetTypeByMetadataName("RiseOn.Bootstrap.BootDeclaration");
            var editorBootStep = compilation.GetTypeByMetadataName("RiseOn.Bootstrap.Editor.IBootStepEditor");
            var types = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
            var stages = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
            foreach (var tree in compilation.SyntaxTrees) {
                var model = compilation.GetSemanticModel(tree);
                foreach (var syntax in tree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>()) {
                    if (model.GetDeclaredSymbol(syntax) is INamedTypeSymbol type) types.Add(type);
                }
                foreach (var invocation in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()) {
                    if (model.GetSymbolInfo(invocation).Symbol is IMethodSymbol method && method.Name is "Stages" && SymbolEqualityComparer.Default.Equals(method.ContainingType, bootDeclaration)) {
                        foreach (var argument in method.TypeArguments.OfType<INamedTypeSymbol>()) stages.Add(argument);
                    }
                }
            }
            var registrations = new List<string>();
            var stageRegistrations = new List<string>();
            var fields = new List<string>();
            var index = 0;
            foreach (var type in types.OrderBy(x => x.ToDisplayString(), StringComparer.Ordinal)) {
                var step = Derives(type, bootStep);
                var editorType = editorBootStep != null && type.AllInterfaces.Contains(editorBootStep, SymbolEqualityComparer.Default);
                if ((!step && !editorType) || type.IsAbstract) continue;
                if (type.Arity > 0 || !Accessible(type)) { Error(type, "Concrete boot types must be nongeneric and accessible from generated code."); continue; }
                var name = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                var members = types.SelectMany(x => x.GetMembers()).Where(x => x.IsStatic && Accessible(x.ContainingType) && x.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal)
                    .Where(x => Exposes(x, type, bootStep, compilation))
                    .GroupBy(x => Storage(x, compilation), SymbolEqualityComparer.Default)
                    .Select(group => group.OrderBy(x => x.DeclaredAccessibility is Accessibility.Public ? 0 : 1).ThenBy(x => x.ToDisplayString(), StringComparer.Ordinal).First()).ToArray();
                if (members.Length > 1) { Error(type, "Expose exactly one static step object; multiple factories are ambiguous."); continue; }
                string factory;
                if (members.Length is 1) factory = members[0].ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "." + members[0].Name;
                else if (type.InstanceConstructors.Any(x => x.Parameters.Length is 0 && x.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal)) {
                    if (step || editorType) {
                        var cache = "instance" + index++;
                        fields.Add("private static " + name + " " + cache + ";");
                        factory = "(" + cache + " ??= new " + name + "())";
                    } else factory = "new " + name + "()";
                } else { Error(type, "Expose an accessible static object of this concrete type, or an accessible parameterless constructor."); continue; }
                var id = Quote(compilation.AssemblyName + ":" + type.ToDisplayString());
                registrations.Add(step ? "global::RiseOn.Bootstrap.BootCatalog.Register(" + id + ", () => " + factory + ", editor);" : "if (editor) global::RiseOn.Bootstrap.Editor.BootEditorCatalog.Register(" + factory + ");");
            }
            foreach (var stage in stages.OrderBy(x => x.ToDisplayString(), StringComparer.Ordinal)) {
                var members = stage.GetMembers().OfType<IFieldSymbol>().Where(x => x.HasConstantValue).ToArray();
                var name = stage.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                if (stage.TypeKind is not TypeKind.Enum || !Accessible(stage) || members.Length is 0) { Error(stage, "Stage metadata requires an accessible, nonempty enum."); continue; }
                stageRegistrations.Add("global::RiseOn.Bootstrap.BootCatalog.RegisterStages(new " + name + "[] { " + string.Join(", ", members.Select(x => name + "." + x.Name)) + " }, new string[] { " + string.Join(", ", members.Select(x => Quote(x.Name))) + " });");
            }
            if (registrations.Count is 0 && stageRegistrations.Count is 0) return;
            var test = compilation.ReferencedAssemblyNames.Any(x => x.Name is "UnityEngine.TestRunner");
            var source = new StringBuilder("// <auto-generated/>\n");
            var alwaysLink = compilation.GetTypeByMetadataName("UnityEngine.Scripting.AlwaysLinkAssemblyAttribute");
            if ((!test || stageRegistrations.Count > 0) && !compilation.Assembly.GetAttributes().Any(x => SymbolEqualityComparer.Default.Equals(x.AttributeClass, alwaysLink)))
                source.AppendLine("[assembly: global::UnityEngine.Scripting.AlwaysLinkAssembly]");
            source.AppendLine("namespace RiseOn.Bootstrap.Generated { internal static class Catalog {");
            foreach (var field in fields) source.AppendLine(field);
            source.AppendLine("private static void Register(bool editor) {");
            foreach (var registration in registrations) source.AppendLine(registration);
            foreach (var registration in stageRegistrations) source.AppendLine(registration);
            source.AppendLine("}");
            if (!test) {
                source.AppendLine("[global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)] private static void Runtime() { Register(false); }");
                source.AppendLine("#if UNITY_EDITOR\n[global::UnityEditor.InitializeOnLoadMethod] private static void Editor() { Register(true); }\n#endif");
            } else source.AppendLine("internal static void RegisterTests() { Register(false); }");
            source.AppendLine("}");
            if (test && stageRegistrations.Count > 0) {
                source.AppendLine("internal static class TestStages {");
                source.AppendLine("[global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]");
                source.AppendLine("#if UNITY_EDITOR\n[global::UnityEditor.InitializeOnLoadMethod]\n#endif");
                source.AppendLine("private static void Register() {");
                foreach (var registration in stageRegistrations) source.AppendLine(registration);
                source.AppendLine("} }");
            }
            source.AppendLine("}");
            context.AddSource("RiseOn.Bootstrap.Catalog.g.cs", SourceText.From(source.ToString(), Encoding.UTF8));

            void Error(ISymbol symbol, string message) { context.ReportDiagnostic(Diagnostic.Create(invalid, symbol.Locations.FirstOrDefault(), symbol.ToDisplayString() + ": " + message)); }
        }
        private static ISymbol Storage(ISymbol member, Compilation compilation) {
            var visited = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
            while (member is IPropertySymbol && visited.Add(member)) {
                var declaration = member.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() as PropertyDeclarationSyntax;
                if (declaration == null) break;
                var expression = declaration.ExpressionBody?.Expression;
                var getter = declaration.AccessorList?.Accessors.FirstOrDefault(x => x.Keyword.ValueText is "get");
                if (expression == null) expression = getter?.ExpressionBody?.Expression;
                if (expression == null && getter?.Body?.Statements.Count is 1 && getter.Body.Statements[0] is ReturnStatementSyntax returned) expression = returned.Expression;
                if (expression == null) break;
                var referenced = compilation.GetSemanticModel(expression.SyntaxTree).GetSymbolInfo(expression).Symbol;
                if (referenced is not (IFieldSymbol or IPropertySymbol) || !referenced.IsStatic) break;
                member = referenced;
            }
            return member;
        }
        private static bool Exposes(ISymbol member, INamedTypeSymbol step, INamedTypeSymbol bootStep, Compilation compilation) {
            var declared = member is IPropertySymbol property && property.GetMethod != null && property.Parameters.Length is 0 ? property.Type : member is IFieldSymbol field ? field.Type : null;
            if (SymbolEqualityComparer.Default.Equals(declared, step)) return true;
            if (!SymbolEqualityComparer.Default.Equals(declared, bootStep)) return false;
            foreach (var reference in member.DeclaringSyntaxReferences) {
                var syntax = reference.GetSyntax();
                var expressions = new List<Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionSyntax>();
                if (syntax is PropertyDeclarationSyntax declaration) {
                    if (declaration.ExpressionBody != null) expressions.Add(declaration.ExpressionBody.Expression);
                    if (declaration.Initializer != null) expressions.Add(declaration.Initializer.Value);
                    foreach (var getter in declaration.AccessorList?.Accessors.Where(x => x.Keyword.ValueText is "get") ?? Enumerable.Empty<AccessorDeclarationSyntax>()) {
                        if (getter.ExpressionBody != null) expressions.Add(getter.ExpressionBody.Expression);
                        if (getter.Body != null) expressions.AddRange(getter.Body.Statements.OfType<ReturnStatementSyntax>().Where(x => x.Expression != null).Select(x => x.Expression));
                    }
                } else if (syntax is VariableDeclaratorSyntax variable && variable.Initializer != null) expressions.Add(variable.Initializer.Value);
                var model = compilation.GetSemanticModel(syntax.SyntaxTree);
                if (expressions.Any(expression => SymbolEqualityComparer.Default.Equals(model.GetTypeInfo(expression).Type, step))) return true;
            }
            return false;
        }
        private static bool Derives(INamedTypeSymbol type, INamedTypeSymbol root) {
            for (var parent = type.BaseType; parent != null; parent = parent.BaseType) if (SymbolEqualityComparer.Default.Equals(parent, root)) return true;
            return false;
        }
        private static bool Accessible(INamedTypeSymbol type) {
            for (var current = type; current != null; current = current.ContainingType) if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal) || current.Arity > 0) return false;
            return true;
        }
        private static string Quote(string value) { return SymbolDisplay.FormatLiteral(value, true); }
    }
}