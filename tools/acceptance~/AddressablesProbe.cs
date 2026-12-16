using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

internal static class AddressablesProbe {
    public static void Run() {
        var result = new Result();
        try {
            var assembly = CompilationPipeline.GetAssemblies().Single(x => x.name is "RiseOn.Bootstrap.Addressables");
            if (!File.Exists(assembly.outputPath) || !assembly.defines.Contains("BOOTSTRAPPER_SUPPORT_ADDRESSABLES")) throw new Exception("Addressables integration was gated out.");
            var catalog = typeof(RiseOn.Bootstrap.BootstrapSdk).Assembly.GetType("RiseOn.Bootstrap.BootCatalog");
            var entries = (System.Collections.IDictionary)catalog.GetField("editor", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
            if (!entries.Keys.Cast<string>().Any(x => x.StartsWith("RiseOn.Bootstrap.Addressables:"))) throw new Exception("Addressables step was not registered by the generator.");
            result.ok = true;
        } catch (Exception error) { result.error = error.ToString(); Debug.LogException(error); }
        File.WriteAllText("../addressables-result.json", JsonUtility.ToJson(result, true));
        EditorApplication.Exit(result.ok ? 0 : 9);
    }
    [Serializable] private sealed class Result { public bool ok; public string error; }
}