using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.ProjectWindowCallback;
using UnityEngine;
#if UNITY_6000_7_OR_NEWER
using CreationAction = UnityEditor.ProjectWindowCallback.AssetCreationEndAction;
using CreationId = UnityEngine.EntityId;
#else
using CreationAction = UnityEditor.ProjectWindowCallback.EndNameEditAction;
using CreationId = System.Int32;
#endif

internal static class TemplateProbe {
    public static void Generate() {
        try {
            var type = AppDomain.CurrentDomain.GetAssemblies().Single(x => x.GetName().Name is "RiseOn.Bootstrap.Editor").GetType("RiseOn.Bootstrap.Editor.CreateBootStepAction");
            var action = (UnityEditor.ProjectWindowCallback.AssetCreationEndAction)ScriptableObject.CreateInstance(type);
            action.Action(default(UnityEngine.EntityId), "Assets/StartupProbe.cs", "Packages/com.riseon.bootstrap/Editor/Templates/BootStepTemplate.cs.txt");
            UnityEngine.Object.DestroyImmediate(action);
            EditorApplication.Exit(0);
        } catch (Exception error) { Fail(error); }
    }
    public static void Verify() {
        try {
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/StartupProbeSettings.cs");
            if (script == null || script.GetClass() == null || script.GetClass().Name is not "StartupProbeSettings") throw new Exception("The settings script is not a serializable Unity script.");
            Directory.CreateDirectory("Assets/Resources");
            var settings = ScriptableObject.CreateInstance(script.GetClass());
            AssetDatabase.CreateAsset(settings, "Assets/Resources/StartupProbeSettings.asset");
            AssetDatabase.SaveAssets();
            var stored = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Resources/StartupProbeSettings.asset");
            if (new SerializedObject(stored).FindProperty("m_Script").objectReferenceValue != script) throw new Exception("The generated settings asset lost its script reference.");
            File.WriteAllText("../template-result.json", "{\"ok\":true,\"twoScriptsCompile\":true,\"settingsScriptReferenceStored\":true}");
            EditorApplication.Exit(0);
        } catch (Exception error) { Fail(error); }
    }
    private static void Fail(Exception error) {
        Debug.LogException(error); File.WriteAllText("../template-result.json", JsonUtility.ToJson(new Failure { error = error.ToString() }, true)); EditorApplication.Exit(10);
    }
    [Serializable] private sealed class Failure { public bool ok; public string error; }
}