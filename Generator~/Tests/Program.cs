using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using RiseOn.Bootstrap.Generator;

internal static class Program {
    private const string Contracts = @"
namespace UnityEngine {
    public enum RuntimeInitializeLoadType { AfterAssembliesLoaded }
    public class RuntimeInitializeOnLoadMethodAttribute : System.Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) {} }
}
namespace UnityEngine.Scripting { [System.AttributeUsage(System.AttributeTargets.Assembly)] public class AlwaysLinkAssemblyAttribute : System.Attribute {} }
namespace UnityEditor { public class InitializeOnLoadMethodAttribute : System.Attribute {} }
namespace RiseOn.Bootstrap {
    public abstract class BootStep {}
    public interface IBootDecisionWindow {}
    public class BootDeclaration { public void Stages<T>() where T : struct, System.Enum {} }
    public static class BootCatalog {
        public static System.Func<BootStep> Last;
        public static void Register(string id, System.Func<BootStep> factory, bool editor) { Last = factory; }
        public static void RegisterStages<T>(T[] values, string[] names) where T : struct, System.Enum {}
    }
}
namespace RiseOn.Bootstrap.Editor {
    public interface IBootStepEditor {}
    public static class BootEditorCatalog { public static void Register(IBootStepEditor editor) {} }
}
";

    private static int Main() {
        try { return Run(); }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    private static int Run() {
        if (typeof(BootGenerator).Assembly.GetName().Name is not "RiseOn.Bootstrap.Generator") throw new Exception("Generator assembly identity differs from the published analyzer.");
        var count = 0;
        Check(ref count, "static SDK identity", "public static class Sdk { public static Step Boot {get;} = new Step(); } public class Step : RiseOn.Bootstrap.BootStep {}", null, "() => global::Sdk.Boot");
        Check(ref count, "base-typed SDK identity", "public static class Sdk { private static readonly Step boot = new Step(); public static RiseOn.Bootstrap.BootStep Boot => boot; } public class Step : RiseOn.Bootstrap.BootStep {}", null, "() => global::Sdk.Boot");
        Check(ref count, "base-typed block getter identity", "public static class Sdk { private static readonly Step boot = new Step(); public static RiseOn.Bootstrap.BootStep Boot { get { return boot; } } } public class Step : RiseOn.Bootstrap.BootStep {}", null, "() => global::Sdk.Boot");
        Check(ref count, "base-typed field identity", "public static class Sdk { public static readonly RiseOn.Bootstrap.BootStep Boot = new Step(); } public class Step : RiseOn.Bootstrap.BootStep {}", null, "() => global::Sdk.Boot");
        Check(ref count, "type aliases preserve boot semantics", "using StepBase = RiseOn.Bootstrap.BootStep; using Declaration = RiseOn.Bootstrap.BootDeclaration; public sealed class Step : StepBase {} public enum Phase { Start, End } public class Setup { public void Add(Declaration declaration) { declaration.Stages<Phase>(); } }", null, "RegisterStages(new global::Phase[]");
        Check(ref count, "internal storage and public facade are one object", "public static class Sdk { internal static readonly Step boot = new Step(); public static RiseOn.Bootstrap.BootStep Boot => boot; } public class Step : RiseOn.Bootstrap.BootStep {}", null, "() => global::Sdk.Boot");
        Check(ref count, "different base-typed objects remain ambiguous", "public static class Sdk { private static readonly Step a = new Step(), b = new Step(); public static RiseOn.Bootstrap.BootStep A => a; public static RiseOn.Bootstrap.BootStep B => b; } public class Step : RiseOn.Bootstrap.BootStep {}", "BOOT001");
        Check(ref count, "constructor instance cached", "internal class Step : RiseOn.Bootstrap.BootStep {}", null, "private static global::Step instance0");
        Check(ref count, "prefab views are not constructed by the catalog", "public class Window : RiseOn.Bootstrap.IBootDecisionWindow { private Window(int value) {} } public class Step : RiseOn.Bootstrap.BootStep {}", null, "BootCatalog.Register(");
        Check(ref count, "Editor extension", "public class View : RiseOn.Bootstrap.Editor.IBootStepEditor {}", null, "BootEditorCatalog.Register((instance0 ??=");
        Check(ref count, "private nested type", "public class Sdk { private class Step : RiseOn.Bootstrap.BootStep {} }", "BOOT001");
        Check(ref count, "generic type", "public class Step<T> : RiseOn.Bootstrap.BootStep {}", "BOOT001");
        Check(ref count, "missing constructor", "public class Step : RiseOn.Bootstrap.BootStep { public Step(int value) {} }", "BOOT001");
        Check(ref count, "ambiguous objects", "public static class Sdk { public static Step A = new Step(); public static Step B = new Step(); } public class Step : RiseOn.Bootstrap.BootStep {}", "BOOT001");
        Check(ref count, "stage metadata", "public enum Stage { Begin, End } public class Work { public void Declare(RiseOn.Bootstrap.BootDeclaration d) { d.Stages<Stage>(); } }", null, "RegisterStages(new global::Stage[]");
        Check(ref count, "empty stage enum", "public enum Stage {} public class Work { public void Declare(RiseOn.Bootstrap.BootDeclaration d) { d.Stages<Stage>(); } }", "BOOT001");
        Check(ref count, "NUnit reference preserves production hooks", "public class Step : RiseOn.Bootstrap.BootStep {}", null, "private static void Runtime()", "nunit.framework");
        Check(ref count, "test assembly excludes production hooks", "public class Step : RiseOn.Bootstrap.BootStep {}", null, "RegisterTests()", "UnityEngine.TestRunner");
        Check(ref count, "registration defers throwing constructors", "public class Step : RiseOn.Bootstrap.BootStep { public Step() { throw new System.InvalidOperationException(\"Deferred constructor\"); } }", null, "() => (instance0 ??=", deferred: true);
        Check(ref count, "unreferenced runtime catalog has a linker marker", "public class Step : RiseOn.Bootstrap.BootStep {}", null, "private static void Runtime()", generatedLink: true, splitContracts: true);
        Check(ref count, "existing owner linker marker is not duplicated", "[assembly: UnityEngine.Scripting.AlwaysLinkAssembly] public class Step : RiseOn.Bootstrap.BootStep {}", null, "private static void Runtime()", generatedLink: false);
        Check(ref count, "aliased owner linker marker is not duplicated", "using Linked = UnityEngine.Scripting.AlwaysLinkAssemblyAttribute; [assembly: Linked] public class Step : RiseOn.Bootstrap.BootStep {}", null, "private static void Runtime()", generatedLink: false);
        Check(ref count, "stage-only runtime catalog has a linker marker", "public enum Stage { Begin } public class Work { public void Declare(RiseOn.Bootstrap.BootDeclaration d) { d.Stages<Stage>(); } }", null, "RegisterStages(new global::Stage[]", generatedLink: true);
        Check(ref count, "mixed step and stage catalog has one linker marker", "public class Step : RiseOn.Bootstrap.BootStep {} public enum Stage { Begin } public class Work { public void Declare(RiseOn.Bootstrap.BootDeclaration d) { d.Stages<Stage>(); } }", null, "BootCatalog.Register(", generatedLink: true);
        Check(ref count, "test steps do not root a production assembly", "public class Step : RiseOn.Bootstrap.BootStep {}", null, "RegisterTests()", "UnityEngine.TestRunner", generatedLink: false);
        Check(ref count, "test stage callback is independently rooted", "public class Step : RiseOn.Bootstrap.BootStep {} public enum Stage { Begin } public class Work { public void Declare(RiseOn.Bootstrap.BootDeclaration d) { d.Stages<Stage>(); } }", null, "internal static class TestStages", "UnityEngine.TestRunner", generatedLink: true);
        Check(ref count, "ordinary assembly has no generated roots", "public class Ordinary {}", null, "", generatedLink: false);
        Check(ref count, "player compilation retains runtime registration", "public class Step : RiseOn.Bootstrap.BootStep {}", null, "private static void Runtime()", generatedLink: true, editor: false);
        Check(ref count, "Editor-only extension does not add player roots", "#if UNITY_EDITOR\npublic class View : RiseOn.Bootstrap.Editor.IBootStepEditor {}\n#endif", null, "", generatedLink: false, editor: false);
        Console.WriteLine("Generator checks passed: " + count);
        return 0;

        static void Check(ref int count, string name, string code, string diagnostic, string expected = null, string extraReference = null, bool deferred = false, bool? generatedLink = null, bool splitContracts = false, bool editor = true) {
            var parse = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: editor ? new[] { "UNITY_EDITOR" } : Array.Empty<string>());
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(System.IO.Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path)).ToList();
            if (extraReference != null) {
                var assembly = CSharpCompilation.Create(extraReference, new[] { CSharpSyntaxTree.ParseText("public class ReferenceMarker {}") }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
                using var image = new System.IO.MemoryStream();
                if (!assembly.Emit(image).Success) throw new Exception("Failed to create fixture reference.");
                references.Add(MetadataReference.CreateFromImage(image.ToArray()));
            }
            var contracts = CSharpSyntaxTree.ParseText(Contracts, parse);
            if (splitContracts) {
                var framework = CSharpCompilation.Create("Framework", new[] { contracts }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
                using var image = new System.IO.MemoryStream();
                if (!framework.Emit(image).Success) throw new Exception("Failed to create separate framework reference.");
                references.Add(MetadataReference.CreateFromImage(image.ToArray()));
            }
            var trees = splitContracts ? new[] { CSharpSyntaxTree.ParseText(code, parse) } : new[] { contracts, CSharpSyntaxTree.ParseText(code, parse) };
            var compilation = CSharpCompilation.Create("Fixture", trees, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            GeneratorDriver driver = CSharpGeneratorDriver.Create(new[] { new BootGenerator() }, parseOptions: parse);
            driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
            foreach (var generated in driver.GetRunResult().Results.SelectMany(result => result.GeneratedSources)) {
                if (generated.HintName is not "RiseOn.Bootstrap.Catalog.g.cs") throw new Exception(name + ": unexpected generated output basename " + generated.HintName);
                if (generated.SourceText.ToString().Contains("RiseOn.Bootstrapper")) throw new Exception(name + ": stale generated namespace identity");
            }
            if (diagnostic != null) {
                if (!diagnostics.Any(x => x.Id == diagnostic)) throw new Exception(name + ": expected " + diagnostic);
            } else {
                var errors = output.GetDiagnostics().Where(x => x.Severity is DiagnosticSeverity.Error).ToArray();
                if (errors.Length > 0) throw new Exception(name + ": " + string.Join("; ", errors.Select(x => x.ToString())));
                var source = string.Join("\n", driver.GetRunResult().GeneratedTrees.Select(x => x.ToString()));
                if (!source.Contains(expected)) throw new Exception(name + ": missing generated " + expected);
                var linkAttribute = output.GetTypeByMetadataName("UnityEngine.Scripting.AlwaysLinkAssemblyAttribute");
                var generatedMarkers = driver.GetRunResult().GeneratedTrees.SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.AttributeSyntax>())
                    .Count(attribute => attribute.Name.ToString() is "global::UnityEngine.Scripting.AlwaysLinkAssembly");
                if (generatedLink.HasValue && generatedMarkers != (generatedLink.Value ? 1 : 0)) throw new Exception(name + ": generated linker marker count " + generatedMarkers);
                var ownerMarkers = compilation.Assembly.GetAttributes().Count(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, compilation.GetTypeByMetadataName("UnityEngine.Scripting.AlwaysLinkAssemblyAttribute")));
                var allMarkers = output.Assembly.GetAttributes().Count(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, linkAttribute));
                if (generatedLink.HasValue && allMarkers != ownerMarkers + (generatedLink.Value ? 1 : 0)) throw new Exception(name + ": unexpected assembly linker attributes " + allMarkers);
                if (!editor && source.Contains("private static void Editor()") && output.SyntaxTrees.SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax>()).Any(method => method.Identifier.ValueText is "Editor")) throw new Exception("Player compilation leaked an Editor hook.");
                if (extraReference is "UnityEngine.TestRunner" && source.Contains("private static void Runtime()")) throw new Exception("Test assembly leaked production hooks.");
                if (deferred) {
                    using var stream = new System.IO.MemoryStream();
                    if (!output.Emit(stream).Success) throw new Exception("Failed to emit deferred-constructor fixture.");
                    var loaded = System.Reflection.Assembly.Load(stream.ToArray());
                    loaded.GetType("RiseOn.Bootstrap.Generated.Catalog").GetMethod("Runtime", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, null);
                    var factory = (Delegate)loaded.GetType("RiseOn.Bootstrap.BootCatalog").GetField("Last").GetValue(null);
                    try { factory.DynamicInvoke(); throw new Exception("The throwing factory did not execute."); }
                    catch (System.Reflection.TargetInvocationException exception) when (exception.InnerException is InvalidOperationException) { }
                }
            }
            Console.WriteLine("PASS " + name);
            count++;
        }
    }
}
