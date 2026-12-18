using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Player;
using UnityEngine;

internal static class PlayerCompileProbe {
    public static void Run() {
        var target = Environment.GetCommandLineArgs().Contains("-bootIOS") ? BuildTarget.iOS : BuildTarget.Android;
        var result = new Result { target = target.ToString() };
        try {
            var group = BuildPipeline.GetBuildTargetGroup(target);
            if (!BuildPipeline.IsBuildTargetSupported(group, target)) throw new Exception("The target module is unavailable.");
            var settings = new ScriptCompilationSettings { target = target, group = group, extraScriptingDefines = new[] { "ODIN_INSPECTOR_4_1" } };
            var output = "Library/BootPlayerCompile/" + target;
            Directory.CreateDirectory(output);
            var compiled = PlayerBuildInterface.CompilePlayerScripts(settings, output);
            result.assemblies = compiled.assemblies?.ToArray() ?? Array.Empty<string>();
            var expected = new System.Collections.Generic.List<string> { "RiseOn.Bootstrap", "RiseOn.Bootstrap.CommonSteps", "RiseOn.Bootstrap.Loading", "RiseOn.Bootstrap.Decisions", "RiseOn.Bootstrap.Decisions." + (target is BuildTarget.iOS ? "IOS" : "Android") };
            if (UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Any(x => x.name is "com.unity.addressables")) expected.Add("RiseOn.Bootstrap.Addressables");
            foreach (var name in expected) if (!result.assemblies.Any(path => Path.GetFileNameWithoutExtension(path) == name) || !File.Exists(Path.Combine(output, name + ".dll"))) throw new Exception("A required player assembly is missing: " + name);
            result.ok = true;
        } catch (Exception error) { result.error = error.ToString(); Debug.LogException(error); }
        File.WriteAllText("../player-" + target + ".json", JsonUtility.ToJson(result, true));
        EditorApplication.Exit(result.ok ? 0 : 9);
    }
    [Serializable] private sealed class Result { public bool ok; public string target; public string error; public string[] assemblies; }
}