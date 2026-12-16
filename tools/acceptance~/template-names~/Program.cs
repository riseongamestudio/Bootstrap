using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using RiseOn.Bootstrap.Generator;

// Offline integration test. Templates, validator, action and analyzer are real source/bytes.
// Only AssetDatabase.Refresh and the action's native Unity base are replaced in the action probe.
internal static class Program {
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static string Read(string path) => File.ReadAllText(path, Encoding.UTF8);
    private static void Save(string path, object value) => File.WriteAllText(path, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    private static int Main(string[] args) {
        try { return Run(args); } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    private static int Run(string[] args) {
        var candidate = Path.GetFullPath(args[0]); var build = Path.GetFullPath(args[1]); var sandbox = Path.GetFullPath(args[2]);
        var data = Path.GetFullPath(args[3]); var result = Path.GetFullPath(args[4]);
        var referencePaths = JsonSerializer.Deserialize<string[]>(Read(Path.Combine(data, "references.json")));
        var references = referencePaths.Select(p => MetadataReference.CreateFromFile(p)).ToArray();
        AssemblyLoadContext.Default.Resolving += (context, name) => {
            var choices = new[] { Path.Combine(build, name.Name + ".dll"), Path.Combine(sandbox, "Library", "ScriptAssemblies", name.Name + ".dll") };
            var path = choices.Concat(referencePaths.Where(p => Path.GetFileName(p) == name.Name + ".dll")).FirstOrDefault(File.Exists);
            return path == null ? null : context.LoadFromAssemblyPath(path);
        };
        var editor = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(build, "RiseOn.Bootstrap.Editor.dll"));
        var validation = editor.GetType("RiseOn.Bootstrap.Editor.BootSettingsAuthoring", true).GetMethod("IsValidStepName", BindingFlags.Static | BindingFlags.NonPublic);
        bool Valid(string name) => (bool)validation.Invoke(null, new object[] { name });
        var valid = JsonSerializer.Deserialize<string[]>(Read(Path.Combine(data, "valid-names.json")));
        var invalid = JsonSerializer.Deserialize<string[]>(Read(Path.Combine(data, "invalid-names.json")));
        var validationRows = valid.Select(n => new { name = n, expected = true, actual = Valid(n) }).Concat(invalid.Select(n => new { name = n, expected = false, actual = Valid(n) })).ToArray();
        var outputs = new List<object>(); var failures = new List<string>();
        foreach (var row in validationRows) if (row.actual != row.expected) failures.Add("validator: " + row.name);
        var stepTemplate = Read(Path.Combine(candidate, "Editor/Templates/BootStepTemplate.cs.txt"));
        var settingsTemplate = Read(Path.Combine(candidate, "Editor/Templates/BootStepSettingsTemplate.cs.txt"));
        foreach (var name in valid) {
            var step = stepTemplate.Replace("#SCRIPTNAME#", name); var settings = settingsTemplate.Replace("#SCRIPTNAME#", name);
            var output = Path.Combine(data, "outputs", name); Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, name + ".cs"), step); File.WriteAllText(Path.Combine(output, name + "Settings.cs"), settings);
            foreach (var version in new[] { LanguageVersion.CSharp9, LanguageVersion.Latest }) {
                var parse = new CSharpParseOptions(version, preprocessorSymbols: new[] { "UNITY_EDITOR" });
                var trees = new[] { CSharpSyntaxTree.ParseText(step, parse, name + ".cs"), CSharpSyntaxTree.ParseText(settings, parse, name + "Settings.cs") };
                var input = CSharpCompilation.Create("Template_" + name, trees, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
                GeneratorDriver driver = CSharpGeneratorDriver.Create(new[] { new BootGenerator() }, parseOptions: parse);
                driver = driver.RunGeneratorsAndUpdateCompilation(input, out var compiled, out var generatorDiagnostics);
                using var image = new MemoryStream(); var emitted = compiled.Emit(image);
                var diagnostics = emitted.Diagnostics.Concat(generatorDiagnostics).Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Distinct().ToArray();
                var generated = driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()).ToArray();
                // Verify actual public metadata names, inheritance and signatures, including the Settings script.
                var type = compiled.GetTypeByMetadataName(name); var config = compiled.GetTypeByMetadataName(name + "Settings");
                var sdk = compiled.GetTypeByMetadataName(name + "Sdk"); var stage = compiled.GetTypeByMetadataName(name + "Stage");
                var shape = type?.BaseType?.ToDisplayString() == "RiseOn.Bootstrap.BootStep" && config?.BaseType?.ToDisplayString() == "UnityEngine.ScriptableObject"
                    && sdk?.GetMembers("Boot").OfType<IPropertySymbol>().SingleOrDefault()?.Type.Equals(type, SymbolEqualityComparer.Default) == true
                    && stage?.GetMembers("Initialize").Length == 1;
                if (!emitted.Success || diagnostics.Length != 0 || !shape || generated.Length != 1) failures.Add(name + "/" + version + ": " + string.Join("; ", diagnostics));
                outputs.Add(new { name, languageVersion = version.ToString(), emitted = emitted.Success, shape, diagnostics, assemblySha256 = emitted.Success ? Hash(image.ToArray()) : null,
                    generatedSourceSha256 = generated.Select(t => Hash(Encoding.UTF8.GetBytes(t))).ToArray() });
            }
        }
        // Execute the actual creation action with a narrow native boundary shim. The extracted
        // class text and complete helper source are used unchanged, and hashed in the report.
        var setupPath = Path.Combine(candidate, "Editor/BootEditorSetup.cs");
        var helperPath = Path.Combine(candidate, "Editor/BootSettingsAuthoring.cs");
        var actionText = CSharpSyntaxTree.ParseText(Read(setupPath)).GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single(t => t.Identifier.ValueText == "CreateBootStepAction").ToFullString();
        var shim = "using System; using System.IO; using System.Linq; using System.Text; using UnityEditor; using CreationAction = Shim.CreationAction; using CreationId = System.Int32; namespace Shim { public abstract class CreationAction { public abstract void Action(int id, string path, string resource); } } namespace UnityEditor { public static partial class AssetDatabase { public static int Calls; public static void Refresh() { Calls++; } } } namespace RiseOn.Bootstrap.Editor { " + actionText + " }";
        var guardPath = Path.Combine(candidate, "Editor/BootDeclarationGuard.cs");
        var boundaryPath = Path.Combine(candidate, "tools/acceptance~/template-names~/BoundaryShim.cs.txt");
        var guardSource = Read(guardPath); var boundarySource = Read(boundaryPath);
        var actionCompilation = CSharpCompilation.Create("RiseOn.Bootstrap.Editor", new[] { CSharpSyntaxTree.ParseText(shim), CSharpSyntaxTree.ParseText(Read(helperPath)), CSharpSyntaxTree.ParseText(guardSource), CSharpSyntaxTree.ParseText(boundarySource) }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var actionImage = new MemoryStream(); var actionEmit = actionCompilation.Emit(actionImage);
        if (!actionEmit.Success) throw new Exception("Action boundary shim compile: " + string.Join("; ", actionEmit.Diagnostics));
        var actionAssembly = Assembly.Load(actionImage.ToArray()); var actionType = actionAssembly.GetType("RiseOn.Bootstrap.Editor.CreateBootStepAction", true);
        var action = Activator.CreateInstance(actionType); var method = actionType.GetMethod("Action");
        var scratch = Path.Combine(Path.GetDirectoryName(build), "action-probe"); Directory.CreateDirectory(scratch);
        var oldDirectory = Environment.CurrentDirectory;
        Environment.CurrentDirectory = scratch;
        var application = actionAssembly.GetType("UnityEngine.Application", true);
        var compilationPipeline = actionAssembly.GetType("UnityEditor.Compilation.CompilationPipeline", true);
        var packageInfo = actionAssembly.GetType("UnityEditor.PackageManager.PackageInfo", true);
        var scripting = actionAssembly.GetType("RiseOn.Core.Editor.UnityScriptingTools", true);
        scripting.GetField("Host").SetValue(null, Environment.ProcessPath);
        void SetProject(string root) {
            Directory.CreateDirectory(Path.Combine(root, "Assets"));
            application.GetField("dataPath").SetValue(null, Path.Combine(root, "Assets"));
            packageInfo.GetField("Roots").SetValue(null, Array.Empty<string>());
            var element = actionAssembly.GetType("UnityEditor.Compilation.Assembly", true);
            compilationPipeline.GetField("Inputs").SetValue(null, Array.CreateInstance(element, 0));
            compilationPipeline.GetField("EditorInputs").SetValue(null, null);
            compilationPipeline.GetField("PlayerInputs").SetValue(null, null);
            compilationPipeline.GetField("Owners").SetValue(null, new Dictionary<string,string>(StringComparer.Ordinal));
            actionAssembly.GetType("UnityEditor.AssetDatabase", true).GetField("ImportedPaths").SetValue(null, new HashSet<string>(StringComparer.Ordinal));
        }
        SetProject(scratch);
        var templatePath = Path.Combine(candidate, "Editor/Templates/BootStepTemplate.cs.txt");
        var actionRows = new List<object>();
        void Invoke(string path, string resource) {
            try { method.Invoke(action, new object[] { 0, path, resource }); }
            catch (TargetInvocationException error) { throw error.InnerException; }
        }
        foreach (var name in invalid.Where(n => n != null && n.Length != 0 && n.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !n.Contains('/'))) {
            var path = Path.Combine(scratch, name + ".cs"); var rejected = false;
            try { Invoke(path, templatePath); } catch (ArgumentException) { rejected = true; }
            var untouched = !File.Exists(path) && !File.Exists(Path.Combine(scratch, name + "Settings.cs"));
            actionRows.Add(new { test = "invalid-no-write", name, rejected, untouched }); if (!rejected || !untouched) failures.Add("action accepted: " + name);
        }
        foreach (var name in valid) {
            var path = Path.Combine(scratch, name + ".cs"); var settingsPath = Path.Combine(scratch, name + "Settings.cs");
            Invoke(path, templatePath);
            byte[] Encoded(string text) => new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(text.TrimEnd('\r', '\n').Replace("\r\n", "\n").Replace("\n", "\r\n"))).ToArray();
            var exact = File.ReadAllBytes(path).SequenceEqual(Encoded(stepTemplate.Replace("#SCRIPTNAME#", name))) && File.ReadAllBytes(settingsPath).SequenceEqual(Encoded(settingsTemplate.Replace("#SCRIPTNAME#", name)));
            actionRows.Add(new { test = "valid-paired-output", name, exact }); if (!exact) failures.Add("action encoding: " + name);
            File.Delete(path); File.Delete(settingsPath);
        }
        foreach (var which in new[] { "step", "settings" }) {
            var path = Path.Combine(scratch, "StartupStep.cs"); var settingsPath = Path.Combine(scratch, "StartupStepSettings.cs"); var existing = which == "step" ? path : settingsPath;
            File.WriteAllText(existing, "sentinel"); var rejected = false;
            try { Invoke(path, templatePath); } catch (IOException) { rejected = true; }
            var preserved = Read(existing) == "sentinel" && !File.Exists(which == "step" ? settingsPath : path);
            actionRows.Add(new { test = "existing-" + which, rejected, preserved }); if (!rejected || !preserved) failures.Add("collision overwrote " + which);
            File.Delete(existing);
        }
        var brokenTemplate = Path.Combine(scratch, "BootStepTemplate.cs.txt"); File.WriteAllText(brokenTemplate, stepTemplate);
        var missingSettingsRejected = false;
        try { Invoke(Path.Combine(scratch, "StartupStep.cs"), brokenTemplate); } catch (FileNotFoundException) { missingSettingsRejected = true; }
        var noPartialWrite = !File.Exists(Path.Combine(scratch, "StartupStep.cs")) && !File.Exists(Path.Combine(scratch, "StartupStepSettings.cs"));
        actionRows.Add(new { test = "missing-settings-template", rejected = missingSettingsRejected, noPartialWrite });
        if (!missingSettingsRejected || !noPartialWrite) failures.Add("missing template wrote partial output");
        var multi = MultiPairProbe.Run(candidate, scratch, actionAssembly, references, Invoke, SetProject);
        failures.AddRange(multi.Failures);
        Environment.CurrentDirectory = oldDirectory;
        Save(result, new { multiPairCases = multi.Rows, guardSha256 = Hash(File.ReadAllBytes(guardPath)), declarationProbeSha256 = Hash(File.ReadAllBytes(Path.Combine(candidate,"Editor/Templates/BootDeclarationProbe.cs.txt"))), passed = failures.Count == 0, validatorCases = validationRows, pairedCompilations = outputs, actionCases = actionRows, failures,
            actionClassTextSha256 = Hash(Encoding.UTF8.GetBytes(actionText)), setupSha256 = Hash(File.ReadAllBytes(setupPath)), helperSha256 = Hash(File.ReadAllBytes(helperPath)),
            sourceGenerator = typeof(BootGenerator).Assembly.Location, nativeBoundaryShim = "Native action base, Refresh, Application path, CompilationPipeline/PackageInfo and tool resolver are boundary shims. Real guard, real hidden csc/dotnet process, real Roslyn declaration parser, real templates/model/catalog bytes.", nativeUnityExecuted = false });
        Console.WriteLine($"Template regression: {validationRows.Length} validator cases, {outputs.Count} paired Roslyn+catalog compilations, {actionRows.Count} action cases; {failures.Count} failures.");
        foreach (var failure in failures) Console.WriteLine("FAIL " + failure);
        return failures.Count == 0 ? 0 : 1;
    }
}
internal static class MultiPairProbe {
    internal sealed class Report {
        internal readonly List<object> Rows = new();
        internal readonly List<string> Failures = new();
    }
    private sealed class PartialAssembly : Assembly {
        public override Type[] GetTypes() => throw new ReflectionTypeLoadException(new[] { typeof(MultiPairProbe), null }, new Exception[] { new TypeLoadException("test missing dependency") });
        public override Type GetType(string name, bool throwOnError, bool ignoreCase) => name == "PartialSdk" ? typeof(MultiPairProbe) : null;
    }
    internal static Report Run(string candidate, string scratch, Assembly actionAssembly, MetadataReference[] references, Action<string,string> invoke, Action<string> setProject) {
        var report = new Report(); var root = Path.Combine(scratch,"multi-pair"); Directory.CreateDirectory(root);
        var template = Path.Combine(candidate,"Editor/Templates/BootStepTemplate.cs.txt");
        string Read(string p) => File.ReadAllText(p,Encoding.UTF8);
        string Hash(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant();
        Dictionary<string,string> Snapshot(string folder) => Directory.GetFiles(folder,"*",SearchOption.AllDirectories).ToDictionary(p=>Path.GetRelativePath(folder,p),Hash);
        bool Equal(Dictionary<string,string> a,Dictionary<string,string> b) => a.Count==b.Count && a.All(kv=>b.TryGetValue(kv.Key,out var hash)&&hash==kv.Value);
        var refresh = actionAssembly.GetType("UnityEditor.AssetDatabase",true).GetField("Calls");
        (bool success,string[] errors,string image) Compile(string label, string assets) {
            var parse=new CSharpParseOptions(LanguageVersion.CSharp9,preprocessorSymbols:new[]{"UNITY_EDITOR"});
            var trees=Directory.GetFiles(assets,"*.cs",SearchOption.AllDirectories).Select(p=>CSharpSyntaxTree.ParseText(Read(p),parse,p)).ToArray();
            var input=CSharpCompilation.Create("Multi_"+label,trees,references,new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            GeneratorDriver driver=CSharpGeneratorDriver.Create(new[]{new BootGenerator()},parseOptions:parse);
            driver=driver.RunGeneratorsAndUpdateCompilation(input,out var compiled,out var gd);
            using var bytes=new MemoryStream(); var emitted=compiled.Emit(bytes);
            var errors=emitted.Diagnostics.Concat(gd).Where(d=>d.Severity==DiagnosticSeverity.Error).Select(d=>d.ToString()).Distinct().ToArray();
            return(emitted.Success&&errors.Length==0,errors,emitted.Success?Convert.ToHexString(SHA256.HashData(bytes.ToArray())).ToLowerInvariant():null);
        }
        void Sequence(string label,string[] names,bool separate,bool rejectedLast) {
            var project=Path.Combine(root,label);setProject(project);var assets=Path.Combine(project,"Assets");
            var actions=new List<object>();
            for(int i=0;i<names.Length;i++) {
                var dir=separate?Path.Combine(assets,"dir"+i):assets;Directory.CreateDirectory(dir);
                var path=Path.Combine(dir,names[i]+".cs");var before=Snapshot(assets);var calls=(int)refresh.GetValue(null);
                Exception error=null; try{invoke(path,template);}catch(Exception e){error=e;}
                var expectedReject=rejectedLast&&i==names.Length-1;
                var after=Snapshot(assets);var untouched=Equal(before,after);var noRefresh=(int)refresh.GetValue(null)==calls;
                var accepted=error==null;
                if(accepted==expectedReject || expectedReject&&(!untouched||!noRefresh||error is not IOException))report.Failures.Add(label+" action "+i+": "+error);
                actions.Add(new{name=names[i],accepted,expectedReject,untouched,noRefresh,error=error?.ToString(),beforeHashes=before,afterHashes=after});
            }
            var compilation=Compile(label,assets);
            if(!compilation.success)report.Failures.Add(label+" surviving files failed compilation: "+string.Join(";",compilation.errors));
            report.Rows.Add(new{kind="multi-action",label,names,separate,rejectedLast,actions,compiled=compilation.success,errors=compilation.errors,assemblySha256=compilation.image});
        }
        foreach(var suffix in new[]{"Sdk","Stage","Settings"})foreach(var reverse in new[]{false,true})foreach(var separate in new[]{false,true}) {
            var names=new[]{"StartupStep","StartupStep"+suffix};if(reverse)Array.Reverse(names);
            Sequence(suffix+"_"+reverse+"_"+separate,names,separate,true);
        }
        Sequence("healthy_same",new[]{"Morning","Afternoon","Evening"},false,false);
        Sequence("healthy_separate",new[]{"Morning","Afternoon","Evening"},true,false);
        Sequence("pending_many",new[]{"Morning","Afternoon","Evening","AfternoonStage"},true,true);

        void SourceCase(string label,string text,bool reject,string name="StartupStep",string location="assets",string[] defines=null,bool compile=true) {
            var project=Path.Combine(root,label);setProject(project);var assets=Path.Combine(project,"Assets");
            var sourceRoot=assets;
            if(location!="assets") {sourceRoot=Path.Combine(project,location);Directory.CreateDirectory(sourceRoot);}
            var source=Path.Combine(sourceRoot,"UnrelatedFilename.cs");File.WriteAllText(source,text,Encoding.UTF8);
            if(location=="package")actionAssembly.GetType("UnityEditor.PackageManager.PackageInfo",true).GetField("Roots").SetValue(null,new[]{sourceRoot});
            if(location=="pipeline") {
                var type=actionAssembly.GetType("UnityEditor.Compilation.Assembly",true);var item=Activator.CreateInstance(type);
                type.GetField("sourceFiles").SetValue(item,new[]{source});type.GetField("defines").SetValue(item,defines??Array.Empty<string>());
                var inputs=Array.CreateInstance(type,1);inputs.SetValue(item,0);
                actionAssembly.GetType("UnityEditor.Compilation.CompilationPipeline",true).GetField("Inputs").SetValue(null,inputs);
            }
            var before=Snapshot(project);var calls=(int)refresh.GetValue(null);Exception error=null;
            try{invoke(Path.Combine(assets,name+".cs"),template);}catch(Exception e){error=e;}
            // Probe scratch directories are removed in finally; only pre-existing files
            // and created user scripts participate in this exact write comparison.
            var after=Snapshot(project);var untouched=Equal(before,after);var noRefresh=(int)refresh.GetValue(null)==calls;
            var good=(error!=null)==reject&&(!reject||untouched&&noRefresh&&error is IOException)&&Hash(source)==before[Path.GetRelativePath(project,source)];
            var compiled=compile?Compile(label,assets):(true,Array.Empty<string>(),(string)null);
            if(!good||!compiled.Item1)report.Failures.Add(label+": "+error+"; "+string.Join(";",compiled.Item2));
            report.Rows.Add(new{kind="existing-source",label,text,reject,location,accepted=error==null,untouched,noRefresh,error=error?.ToString(),sourceSha256=Hash(source),beforeHashes=before,afterHashes=after,compiled=compiled.Item1,errors=compiled.Item2,assemblySha256=compiled.Item3});
        }
        SourceCase("arbitrary_class","public class @StartupStep {}",true);
        SourceCase("arbitrary_static","public static class @StartupStepSdk {}",true);
        SourceCase("arbitrary_struct","public struct StartupStepStage {}",true);
        SourceCase("arbitrary_interface","public interface StartupStepSettings {}",true);
        SourceCase("arbitrary_enum","public enum StartupStepSdk { First }",true);
        SourceCase("arbitrary_delegate","public delegate void StartupStepSettings();",true);
        SourceCase("arbitrary_record","public record StartupStepStage;",true,compile:false);
        SourceCase("unicode_short","public class \\u0053tartupStepSdk {}",true);
        SourceCase("unicode_long","public class \\U00000053tartupStepSettings {}",true);
        SourceCase("unicode_ignored_format","public class Startup\\u200dStepStage {}",true);
        SourceCase("namespace_root","namespace StartupStepSdk.Child { public class Other {} }",true);
        SourceCase("pending_package","public class StartupStepStage {}",true,location:"package");
        SourceCase("unlisted_compilation_source","#if ACTIVE\npublic class StartupStepSettings {}\n#endif",true,location:"pipeline",defines:new[]{"ACTIVE"});
        SourceCase("generic_arity","public class StartupStepSdk<T> {} public class StartupStepStage<T,U> {} public delegate void StartupStepSettings<T>();",false);
        SourceCase("qualified_types","namespace User { public class StartupStep {} public enum StartupStepStage { First } public interface StartupStepSettings {} }",false);
        SourceCase("nested_types","public class Container { public class StartupStepSdk {} public class StartupStepSettings {} }",false);
        SourceCase("comments_literals","// public class StartupStep {}\npublic class Holder { const string Text = @\"public class StartupStepSdk { } \\\"; const char Brace = '}'; public string Text2 => $\"{typeof(string).Name} class StartupStepStage\"; }",false);
        SourceCase("inactive_branch","#if NEVER_DEFINED\npublic class StartupStepSdk {}\n#endif",false);
        SourceCase("suffix_is_legitimate","namespace User { public class IsolatedSdk {} }",false,name:"IsolatedSdk");
        SourceCase("file_scoped_namespace","namespace User; public class StartupStepSdk {}",false,compile:false);
        SourceCase("raw_literal","public class RawHolder { const string Text = \"\"\"\npublic class StartupStepSdk {}\n\"\"\"; }",false,compile:false);
        SourceCase("file_local_type","file class StartupStepSdk {}",false,compile:false);

        // Type discovery must keep successfully loaded entries from a partially
        // loadable assembly, rather than ignoring that entire assembly.
        var typesMethod=actionAssembly.GetType("RiseOn.Bootstrap.Editor.BootDeclarationGuard",true).GetMethod("ExistingType",BindingFlags.Static|BindingFlags.NonPublic);
        var existing=(string)typesMethod.Invoke(null,new object[]{new Assembly[]{new PartialAssembly()},new[]{"Unrelated","PartialSdk"}});
        var retained=existing=="PartialSdk";
        report.Rows.Add(new{kind="partial-type-load-exact-lookup",retained});if(!retained)report.Failures.Add("partial type load lost healthy types");

        var loadedInput=CSharpCompilation.Create("LoadedGlobalProbe",new[]{CSharpSyntaxTree.ParseText("public class LoadedGlobalSdk {} public interface LoadedInterfaceStage {} public enum LoadedEnumSettings { X } public delegate void LoadedDelegateSdk(); public class LoadedGenericSdk<T> {}")},references,new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using(var image=new MemoryStream()) {
            var emitted=loadedInput.Emit(image);if(!emitted.Success)throw new Exception(string.Join(";",emitted.Diagnostics));Assembly.Load(image.ToArray());
        }
        foreach(var name in new[]{"LoadedGlobal","LoadedInterface","LoadedEnum","LoadedDelegate"})SourceCase("metadata_"+name,"// No source declares the loaded global type.",true,name);
        SourceCase("metadata_generic_arity","// Generic metadata type does not share the generated arity.",false,"LoadedGeneric");

        foreach(var mode in new[]{"second-open-fails","first-open-fails","broken-probe"}) {
            var project=Path.Combine(root,mode);setProject(project);var assets=Path.Combine(project,"Assets");
            var path=Path.Combine(assets,"Failure.cs");var resource=template;
            if(mode=="second-open-fails")Directory.CreateDirectory(path);
            if(mode=="first-open-fails")path=Path.Combine(assets,"missing","Failure.cs");
            if(mode=="broken-probe") {
                var t=Path.Combine(project,"broken");Directory.CreateDirectory(t);
                foreach(var name in new[]{"BootStepTemplate.cs.txt","BootStepSettingsTemplate.cs.txt"})File.Copy(Path.Combine(candidate,"Editor/Templates",name),Path.Combine(t,name));
                File.WriteAllText(Path.Combine(t,"BootDeclarationProbe.cs.txt"),"intentionally invalid compiler input");
                resource=Path.Combine(t,"BootStepTemplate.cs.txt");
            }
            var before=Snapshot(project);var calls=(int)refresh.GetValue(null);Exception error=null;
            try{invoke(path,resource);}catch(Exception e){error=e;}
            var after=Snapshot(project);var noPartialWrites=Equal(before,after);var noRefresh=(int)refresh.GetValue(null)==calls;
            var cache=Path.Combine(scratch,"Library/RiseOn/Bootstrap/Declarations");
            var cacheClean=!Directory.Exists(cache)||Directory.GetDirectories(cache).Length==0;
            if(error==null||!noPartialWrites||!noRefresh||!cacheClean)report.Failures.Add(mode+": failed path leaked files or refreshed; "+error);
            report.Rows.Add(new{kind="failed-path",mode,rejected=error!=null,noPartialWrites,noRefresh,cacheClean,error=error?.ToString(),beforeHashes=before,afterHashes=after});
        }
        PendingDefineProbe.Run(report, root, actionAssembly, references, invoke, setProject, template);
        return report;
    }
}
// The native boundary supplies separate target arrays and exact path-graph
// results. The complete production guard and declaration compiler run unchanged.
internal static class PendingDefineProbe {
    internal static void Run(MultiPairProbe.Report report, string root, Assembly actionAssembly, MetadataReference[] references, Action<string,string> invoke, Action<string> setProject, string template) {
        var pipeline = actionAssembly.GetType("UnityEditor.Compilation.CompilationPipeline", true);
        var itemType = actionAssembly.GetType("UnityEditor.Compilation.Assembly", true);
        var refresh = actionAssembly.GetType("UnityEditor.AssetDatabase", true).GetField("Calls");
        string Hash(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant();
        Dictionary<string,string> Files(string p) => Directory.GetFiles(p,"*",SearchOption.AllDirectories).ToDictionary(f=>Path.GetRelativePath(p,f),Hash);
        Array Context(string name, string[] defines, string known) {
            if (defines == null) return Array.CreateInstance(itemType,0);
            var items = Array.CreateInstance(itemType,2);
            for (var i=0;i<2;i++) {
                var item=Activator.CreateInstance(itemType);
                itemType.GetField("name").SetValue(item,i==0?name:"Unrelated");
                itemType.GetField("defines").SetValue(item,i==0?defines:new[]{"OTHER_ASSEMBLY_FEATURE","VERSION_FEATURE","EDITOR_VERSION","PLAYER_VERSION"});
                itemType.GetField("sourceFiles").SetValue(item,i==0?Array.Empty<string>():new[]{known});items.SetValue(item,i);
            }
            return items;
        }
        void Case(string label, string expression, bool reject, string[] editor, string[] player, bool distant=false, bool sameName=false, bool fallback=false) {
            var project=Path.Combine(root,"defines-"+label);setProject(project);var assets=Path.Combine(project,"Assets");
            var dir=distant?Path.Combine(assets,"Distant","Asmref"):assets;Directory.CreateDirectory(dir);
            var pending=Path.Combine(dir,"Pending.cs");
            var text="#if "+expression+"\npublic static class StartupStepSdk {}\n#endif\n";File.WriteAllText(pending,text);
            var known=Path.Combine(project,"Other.cs");File.WriteAllText(known,"public class OtherKnownType {}\n");
            var name=fallback?"Assembly-CSharp":"Company.Feature.Runtime";
            var owners=(Dictionary<string,string>)pipeline.GetField("Owners").GetValue(null);owners[Path.GetFullPath(pending)]=name+".dll";
            // Fixtures retain actual asmdef/asmref shape; their native graph
            // resolution is represented by the API result above, not reimplemented.
            if (!fallback) {
                var definition=Path.Combine(project,"Definitions");Directory.CreateDirectory(definition);
                File.WriteAllText(Path.Combine(definition,"Feature.asmdef"),"{\"name\":\"Company.Feature.Runtime\"}");
                if(distant) { var reference=Path.Combine(dir,"Feature.asmref");File.WriteAllText(reference,"{\"reference\":\"Company.Feature.Runtime\"}"); ((HashSet<string>)actionAssembly.GetType("UnityEditor.AssetDatabase", true).GetField("ImportedPaths").GetValue(null)).Add(Path.GetFullPath(reference)); }
            }
            pipeline.GetField("EditorInputs").SetValue(null,fallback?Array.CreateInstance(itemType,0):Context(name,editor,known));
            pipeline.GetField("PlayerInputs").SetValue(null,fallback?Array.CreateInstance(itemType,0):Context(name,player,known));
            if(sameName) {
                var otherDir=Path.Combine(assets,"OtherRoot");Directory.CreateDirectory(otherDir);var other=Path.Combine(otherDir,"Pending.cs");
                File.WriteAllText(other,"#if OTHER_ASSEMBLY_FEATURE\npublic static class StartupStepSdk {}\n#endif\n");owners[Path.GetFullPath(other)]="Assembly-CSharp.dll";
            }
            var before=Files(project);var calls=(int)refresh.GetValue(null);Exception error=null;
            try {invoke(Path.Combine(assets,"StartupStep.cs"),template);}catch(Exception e){error=e;}
            var after=Files(project);var preserved=before.Count==after.Count&&before.All(p=>after.TryGetValue(p.Key,out var hash)&&hash==p.Value);
            var noRefresh=calls==(int)refresh.GetValue(null);var compilations=new List<object>();var compiled=true;
            foreach(var defines in new[]{editor,player}.Where(d=>d!=null)) {
                var parse=new CSharpParseOptions(LanguageVersion.CSharp9,preprocessorSymbols:defines);
                var trees=new List<SyntaxTree>{CSharpSyntaxTree.ParseText(text,parse,pending)};
                if(error==null)foreach(var file in new[]{"StartupStep.cs","StartupStepSettings.cs"})trees.Add(CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(assets,file)),parse,file));
                var c=CSharpCompilation.Create("Define_"+label,trees,references,new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
                using var bytes=new MemoryStream();var emitted=c.Emit(bytes);compiled &= emitted.Success;
                compilations.Add(new{defines,compiled=emitted.Success,errors=emitted.Diagnostics.Where(d=>d.Severity==DiagnosticSeverity.Error).Select(d=>d.ToString()).ToArray()});
            }
            var ok=(error!=null)==reject&&(!reject||error is IOException&&preserved&&noRefresh)&&compiled;
            if(!ok)report.Failures.Add("pending defines "+label+": "+error);
            report.Rows.Add(new{kind="pending-target-defines",label,expression,reject,accepted=error==null,ok,preserved,noRefresh,before,after,error=error?.ToString(),compilations});
        }
        var E=new[]{"UNITY_EDITOR"};var P=Array.Empty<string>();
        Case("foreign-negation","!OTHER_ASSEMBLY_FEATURE",true,E,P);
        Case("foreign-disabled","OTHER_ASSEMBLY_FEATURE",false,E,P);
        Case("own-active","FEATURE",true,new[]{"UNITY_EDITOR","FEATURE"},new[]{"FEATURE"});
        Case("own-inactive-negation","!FEATURE",false,new[]{"UNITY_EDITOR","FEATURE"},new[]{"FEATURE"});
        Case("player-negation","!VERSION_FEATURE",true,new[]{"UNITY_EDITOR","VERSION_FEATURE"},P);
        Case("editor-negation","!VERSION_FEATURE",true,E,new[]{"VERSION_FEATURE"});
        Case("no-target-union","EDITOR_VERSION && PLAYER_VERSION",false,new[]{"UNITY_EDITOR","EDITOR_VERSION"},new[]{"PLAYER_VERSION"});
        Case("editor-only-disabled","!UNITY_EDITOR",false,E,null);
        Case("asmref-active","FEATURE",true,new[]{"UNITY_EDITOR","FEATURE"},new[]{"FEATURE"},distant:true);
        Case("asmref-disabled","!FEATURE",false,new[]{"UNITY_EDITOR","FEATURE"},new[]{"FEATURE"},distant:true);
        Case("same-leaf-names","OTHER_ASSEMBLY_FEATURE",false,E,P,sameName:true);
        Case("default-empty-player","!UNITY_EDITOR",true,E,P,fallback:true);
        Case("default-empty-inactive","OTHER_ASSEMBLY_FEATURE",false,E,P,fallback:true);
    }
}