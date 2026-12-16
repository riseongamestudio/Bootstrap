using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using RiseOn.Core.Editor;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace RiseOn.Bootstrap.Editor {
    // Runs only at the creation boundary. No update callback, stale reservations or
    // filename-to-type assumptions: pending scripts are parsed by Unity's own Roslyn.
    internal static class BootDeclarationGuard {
        [Serializable] private sealed class Source {
            public string Path;
            public string Text;
            public string[] Defines;
        }
        [Serializable] private sealed class Request {
            public string[] Names;
            public Source[] Sources;
        }

        internal static void EnsureAvailable(string name, string template) {
            var names = new HashSet<string>(new[] { name, name + "Sdk", name + "Stage", name + "Settings" }, StringComparer.Ordinal);
            var existing = ExistingType(AppDomain.CurrentDomain.GetAssemblies(), names);
            if (existing != null) throw new IOException("A global type already declares '" + existing + "'. Choose another step name.");

            var assemblies = CompilationPipeline.GetAssemblies(AssembliesType.Editor).Concat(CompilationPipeline.GetAssemblies(AssembliesType.Player)).ToArray();
            var packages = PackageInfo.GetAllRegisteredPackages();
            var sources = new List<Source>();
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var assembly in assemblies) {
                foreach (var path in assembly.sourceFiles) {
                    var full = FilePath(path, packages);
                    var disk = DiskPath(full);
                    if (!File.Exists(disk)) {
                        if (File.Exists(full)) throw new IOException("The active declaration source path is not readable before creating scripts: " + full);
                        continue; // A deleted script can remain in Unity's last compilation list.
                    }
                    sources.Add(new Source { Path = full, Text = File.ReadAllText(disk), Defines = assembly.defines });
                    known.Add(full);
                }
            }
            // CompilationPipeline/AssetDatabase can lag behind more than one accepted
            // creation. Read the real Assets and registered package trees as well.
            // Resolve the owning assembly through Unity's assembly graph, not a
            // filename or common directory prefix (asmrefs can add distant roots).
            // Editor and Player are separate parses, even for the same assembly:
            // their UNITY_EDITOR/platform/version symbols need not be equal.
            var contexts = assemblies.ToLookup(a => a.name, StringComparer.Ordinal);
            // Immutable dependencies contribute through their actual compilation
            // graph above. Only mutable roots can contain new authoring files.
            var roots = new[] { Application.dataPath }.Concat(packages.Where(p => p.source == UnityEditor.PackageManager.PackageSource.Local || p.source == UnityEditor.PackageManager.PackageSource.Embedded).Select(p => p.resolvedPath));
            var pending = roots.Where(Directory.Exists).SelectMany(Scripts).Select(System.IO.Path.GetFullPath).Where(known.Add).Select(full => new { Full = full, Asset = AssetPath(full, packages) }).ToArray();
            foreach (var source in pending) EnsureImportedBoundaries(source.Full, packages);
            var owners = pending.Select(source => new { source.Full, source.Asset, Name = CompilationPipeline.GetAssemblyNameFromScriptPath(source.Asset) }).ToArray();
            foreach (var source in owners) if (string.IsNullOrEmpty(source.Name)) throw new IOException("Cannot resolve the compilation assembly for pending script: " + source.Full);
            foreach (var group in owners.GroupBy(source => source.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? source.Name.Substring(0, source.Name.Length - 4) : source.Name, StringComparer.Ordinal)) {
                var assemblyName = group.Key;
                var pendingContexts = contexts[assemblyName].Select(a => a.defines).ToArray();
                if (pendingContexts.Length == 0) {
                    var definition = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assemblyName);
                    // An imported definition with an imported script, absent from
                    // both native target graphs, is an inactive assembly. A newly
                    // authored/empty definition has no such evidence: fail closed.
                    if (!string.IsNullOrEmpty(definition) && AssetDatabase.LoadMainAssetAtPath(definition) != null && group.Any(source => AssetDatabase.LoadMainAssetAtPath(source.Asset) is MonoScript)) continue;
                    var editorOnly = assemblyName == "Assembly-CSharp-Editor" || assemblyName == "Assembly-CSharp-Editor-firstpass";
                    var runtime = assemblyName == "Assembly-CSharp" || assemblyName == "Assembly-CSharp-firstpass";
                    if (!editorOnly && !runtime) throw new IOException("No compilation context is available for pending script assembly '" + assemblyName + "'. Import its assembly definition before creating scripts.");
                    var builder = new AssemblyBuilder(System.IO.Path.Combine("Library", "RiseOn", "Bootstrap", "Declarations.dll"), new[] { group.First().Asset }) { flags = AssemblyBuilderFlags.EditorAssembly };
                    var responseDefines = CompilationPipeline.GetResponseFileDefinesFromAssemblyName(assemblyName);
                    if (responseDefines == null) {
                        // No imported script means the predefined assembly is not
                        // registered yet. Its standard project response file still
                        // applies; let Unity parse it rather than guessing symbols.
                        const string responsePath = "Assets/csc.rsp";
                        if (File.Exists(System.IO.Path.Combine(Application.dataPath, "csc.rsp"))) {
                            var response = CompilationPipeline.ParseResponseFile(responsePath, System.IO.Path.GetDirectoryName(Application.dataPath), builder.defaultReferences.Select(System.IO.Path.GetDirectoryName).Distinct().ToArray());
                            if (response.Errors != null && response.Errors.Length > 0) throw new IOException("The predefined assembly response file is invalid before creating scripts: " + string.Join("; ", response.Errors));
                            responseDefines = response.Defines;
                        }
                    }
                    responseDefines ??= Array.Empty<string>();
                    var editorDefines = builder.defaultDefines.Concat(responseDefines).Distinct().ToArray();
                    if (runtime) {
                        builder.flags = AssemblyBuilderFlags.None;
                        pendingContexts = new[] { editorDefines, builder.defaultDefines.Concat(responseDefines).Distinct().ToArray() };
                    } else pendingContexts = new[] { editorDefines };
                }
                foreach (var source in group) {
                    var text = File.ReadAllText(DiskPath(source.Full));
                    foreach (var defines in pendingContexts) sources.Add(new Source { Path = source.Full, Text = text, Defines = defines });
                }
            }

            var folder = System.IO.Path.GetFullPath("Library/RiseOn/Bootstrap/Declarations/" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try {
                var (dotnet, compiler, framework) = UnityScriptingTools.Resolve();
                var executable = System.IO.Path.Combine(folder, "Probe.dll");
                var sourceTemplate = template;
                if (!System.IO.Path.IsPathRooted(sourceTemplate)) {
                    var assetPath = sourceTemplate.Replace('\\', '/');
                    var package = PackageInfo.FindForAssetPath(assetPath);
                    var prefix = package == null ? null : "Packages/" + package.name + "/";
                    sourceTemplate = prefix != null && assetPath.StartsWith(prefix, StringComparison.Ordinal)
                        ? System.IO.Path.Combine(package.resolvedPath, assetPath.Substring(prefix.Length))
                        : System.IO.Path.GetFullPath(sourceTemplate);
                }
                // The compiler runs in an owned temporary directory, so Unity's
                // virtual Packages path must be resolved before crossing processes.
                var probe = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(sourceTemplate), "BootDeclarationProbe.cs.txt"));
                var references = Directory.GetFiles(framework, "*.dll").Where(Managed).Concat(new[] {
                    System.IO.Path.Combine(compiler, "Microsoft.CodeAnalysis.dll"), System.IO.Path.Combine(compiler, "Microsoft.CodeAnalysis.CSharp.dll")
                });
                var response = System.IO.Path.Combine(folder, "build.rsp");
                File.WriteAllLines(response, new[] { "-nologo", "-nostdlib", "-target:exe", "-out:" + Quote(executable), Quote(probe) }.Concat(references.Select(p => "-reference:" + Quote(p))));
                Run(dotnet, "exec " + Quote(System.IO.Path.Combine(compiler, "csc.dll")) + " @" + Quote(response), folder);
                foreach (var dependency in new[] { "Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll", "System.Collections.Immutable.dll", "System.Reflection.Metadata.dll" }) {
                    var path = System.IO.Path.Combine(compiler, dependency);
                    if (File.Exists(path)) File.Copy(path, System.IO.Path.Combine(folder, dependency));
                }
                File.Copy(System.IO.Path.Combine(compiler, "csc.runtimeconfig.json"), System.IO.Path.Combine(folder, "Probe.runtimeconfig.json"));
                var request = System.IO.Path.Combine(folder, "request.json");
                File.WriteAllText(request, JsonUtility.ToJson(new Request { Names = names.ToArray(), Sources = sources.ToArray() }));
                Run(dotnet, Quote(executable) + " " + Quote(request), folder);
            } finally {
                Directory.Delete(folder, true);
            }
        }

        private static string DiskPath(string path) {
            var full = System.IO.Path.GetFullPath(path);
            // Windows Mono File.Exists accepts a long path which FileStream can
            // otherwise reject at MAX_PATH. Read the current disk bytes, never a
            // possibly stale imported MonoScript.text snapshot.
            if (System.IO.Path.DirectorySeparatorChar != '\\' || full.StartsWith(@"\\?\", StringComparison.Ordinal)) return full;
            return full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full.Substring(2) : @"\\?\" + full;
        }

        private static string FilePath(string path, PackageInfo[] packages) {
            var asset = path.Replace('\\', '/');
            while (asset.StartsWith("./", StringComparison.Ordinal)) asset = asset.Substring(2);
            foreach (var package in packages) {
                var prefix = "Packages/" + package.name + "/";
                if (asset.StartsWith(prefix, StringComparison.Ordinal)) return System.IO.Path.GetFullPath(System.IO.Path.Combine(package.resolvedPath, asset.Substring(prefix.Length)));
            }
            return System.IO.Path.GetFullPath(path);
        }

        private static void EnsureImportedBoundaries(string full, PackageInfo[] packages) {
            var folder = System.IO.Path.GetDirectoryName(full);
            while (!string.IsNullOrEmpty(folder)) {
                var asset = AssetPath(System.IO.Path.Combine(folder, "__boundary__"), packages);
                foreach (var boundary in Directory.EnumerateFiles(folder, "*.asmdef").Concat(Directory.EnumerateFiles(folder, "*.asmref")).Where(path => UnityName(System.IO.Path.GetFileName(path)))) {
                    if (AssetDatabase.LoadMainAssetAtPath(AssetPath(boundary, packages)) == null) throw new IOException("Import the pending assembly definition or reference before creating scripts: " + boundary);
                }
                if (asset == "Assets/__boundary__" || asset.StartsWith("Packages/", StringComparison.Ordinal) && asset.Count(c => c == '/') == 2) break;
                folder = System.IO.Path.GetDirectoryName(folder);
            }
        }

        private static string AssetPath(string full, PackageInfo[] packages) {
            var normalized = full.Replace('\\', '/');
            var assets = System.IO.Path.GetFullPath(Application.dataPath).Replace('\\', '/').TrimEnd('/') + "/";
            if (normalized.StartsWith(assets, StringComparison.OrdinalIgnoreCase)) return "Assets/" + normalized.Substring(assets.Length);
            foreach (var package in packages) {
                var root = System.IO.Path.GetFullPath(package.resolvedPath).Replace('\\', '/').TrimEnd('/') + "/";
                if (normalized.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return "Packages/" + package.name + "/" + normalized.Substring(root.Length);
            }
            throw new IOException("Cannot map the pending script to a Unity asset path: " + full);
        }

        internal static string ExistingType(IEnumerable<System.Reflection.Assembly> assemblies, IEnumerable<string> names) {
            // Exact metadata lookup includes static classes, interfaces and enums.
            // It neither loads every unrelated type (some plugin types may have
            // missing dependencies) nor confuses generic arity or nested names.
            foreach (var assembly in assemblies) foreach (var name in names) {
                if (assembly.GetType(name, false, false) != null) return name;
            }
            return null;
        }

        private static IEnumerable<string> Scripts(string root) {
            foreach (var path in Directory.EnumerateFiles(root, "*.cs")) if (UnityName(System.IO.Path.GetFileName(path))) yield return path;
            foreach (var folder in Directory.EnumerateDirectories(root)) {
                var name = System.IO.Path.GetFileName(folder);
                // Unity does not import hidden folders or tools/samples ending in '~'.
                if (!UnityName(name)) continue;
                foreach (var path in Scripts(folder)) yield return path;
            }
        }

        private static bool UnityName(string name) => !name.StartsWith(".", StringComparison.Ordinal) && !name.EndsWith("~", StringComparison.Ordinal) && !name.Equals("CVS", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);

        private static bool Managed(string path) {
            using var stream = File.OpenRead(path);
            using var reader = new BinaryReader(stream);
            stream.Position = 0x3c;
            var pe = reader.ReadUInt32();
            stream.Position = pe;
            if (reader.ReadUInt32() != 0x00004550) return false;
            stream.Position = pe + 24;
            var magic = reader.ReadUInt16();
            if (magic is not (0x10b or 0x20b)) return false;
            stream.Position = pe + 24 + (magic is 0x20b ? 112 : 96) + 14 * 8;
            return reader.ReadUInt32() != 0;
        }

        private static string Quote(string value) {
            if (value.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0) throw new ArgumentException("Invalid process path.");
            return "\"" + value + "\"";
        }

        private static void Run(string executable, string arguments, string folder) {
            using var process = new Process { StartInfo = new ProcessStartInfo(executable, arguments) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = folder
            } };
            var env = process.StartInfo.EnvironmentVariables;
            env["DOTNET_GENERATE_ASPNET_CERTIFICATE"] = "false";
            env["DOTNET_ADD_GLOBAL_TOOLS_TO_PATH"] = "false";
            env["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
            env["DOTNET_NOLOGO"] = "1";
            env["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1";
            env["DOTNET_CLI_HOME"] = folder;
            env["TEMP"] = env["TMP"] = env["APPDATA"] = env["LOCALAPPDATA"] = folder;
            env["NUGET_PACKAGES"] = System.IO.Path.Combine(folder, "nuget");
            env["NUGET_HTTP_CACHE_PATH"] = System.IO.Path.Combine(folder, "http");
            env["NUGET_PLUGINS_CACHE_PATH"] = System.IO.Path.Combine(folder, "plugins");
            env["DOTNET_gcServer"] = "0";
            var output = new StringBuilder();
            void Record(string line) { if (line != null) lock (output) output.AppendLine(line); }
            process.OutputDataReceived += (_, e) => Record(e.Data);
            process.ErrorDataReceived += (_, e) => Record(e.Data);
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            if (!process.WaitForExit(60000)) {
                process.Kill();
                process.WaitForExit();
                throw new IOException("Bootstrap declaration check timed out before creating scripts.");
            }
            process.WaitForExit(); // Drain asynchronous output before inspecting the result.
            if (process.ExitCode != 0) throw new IOException("Bootstrap declaration check rejected creation: " + output);
        }
    }
}