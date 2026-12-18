using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

internal static class SandboxCompileProbe {
    public static void Run() {
        var result = new Result();
        try {
            if (EditorUtility.scriptCompilationFailed) throw new Exception("Sandbox scripts failed to compile.");
            var expected = new[] { "RiseOn.Bootstrap", "RiseOn.Bootstrap.Editor", "RiseOn.Bootstrap.Loading", "RiseOn.Bootstrap.CommonSteps", "RiseOn.Bootstrap.Decisions", "RiseOn.Bootstrap.Decisions.Android", "RiseOn.Bootstrap.Decisions.IOS" };
            var assemblies = CompilationPipeline.GetAssemblies();
            foreach (var name in expected) {
                var assembly = assemblies.Single(x => x.name == name);
                if (!File.Exists(assembly.outputPath) || !assembly.defines.Contains("ODIN_INSPECTOR_4_1")) throw new Exception("Missing compiled sandbox assembly: " + name);
            }
            result.ok = true; result.assemblies = expected;
        } catch (Exception error) { result.error = error.ToString(); Debug.LogException(error); }
        File.WriteAllText("../sandbox-result.json", JsonUtility.ToJson(result, true));
        EditorApplication.Exit(result.ok ? 0 : 11);
    }
    [Serializable] private sealed class Result { public bool ok; public string error; public string[] assemblies; }
}