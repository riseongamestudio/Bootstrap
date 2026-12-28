using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RiseOn.Core;
using RiseOn.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Bootstrap.Editor {
    [InitializeOnLoad]
    internal static class BootEditorSetup {
        static BootEditorSetup() {
            BootstrapSdk.simulations = Simulations;
            BootstrapSdk.editorSceneGuid = () => SessionState.GetString("RiseOn.Bootstrap.InitialSceneGuid", "");
            EditorApplication.pauseStateChanged += state => BootstrapSdk.SetPaused(state is PauseState.Paused);
            // Step and dependency errors are logged by the boot run itself.
            PlayCheck.Register("Bootstrap", BootSettingsProvider.Path, () => BootstrapSdk.testMarker?.Invoke() is true ? Array.Empty<string>() : BootValidator.ConfigurationErrors());
            EditorApplication.playModeStateChanged += state => {
                if (state is PlayModeStateChange.ExitingEditMode) {
                    SessionState.SetString("RiseOn.Bootstrap.InitialSceneGuid", InitialSceneGuid());
                }
                if (state is PlayModeStateChange.ExitingPlayMode) BootstrapSdk.Stop();
            };
        }
        internal static string InitialSceneGuid() {
            var startScene = UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene;
            var path = startScene != null ? AssetDatabase.GetAssetPath(startScene) : UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
            return AssetDatabase.AssetPathToGUID(path);
        }
        private static Dictionary<string, (int, double)> Simulations() {
            return BootCatalog.editor.Keys.ToDictionary(x => x, x => (EditorDevice.GetInt("RiseOn.Bootstrap.Simulation." + x), 10d));
        }
        [MenuItem("Assets/Create/RiseOn/Boot Step", false, 100)]
        private static void CreateStep() {
            const string source = "Packages/com.riseon.bootstrap/Editor/Templates/BootStepTemplate.cs.txt";
            if (!File.Exists(source)) throw new InvalidOperationException("The Bootstrap step template is missing.");
            ProjectWindowUtil.StartNameEditingIfProjectWindowExists(default(UnityEngine.EntityId), ScriptableObject.CreateInstance<CreateBootStepAction>(), "StartupStep.cs", EditorGUIUtility.IconContent("cs Script Icon").image as Texture2D, source);
        }
    }

    internal sealed class CreateBootStepAction : UnityEditor.ProjectWindowCallback.AssetCreationEndAction {
        public override void Action(UnityEngine.EntityId instanceId, string pathName, string resourceFile) {
            var name = Path.GetFileNameWithoutExtension(pathName);
            if (!BootSettingsAuthoring.IsValidStepName(name)) throw new ArgumentException("Choose a valid C# class name that does not conflict with generated methods or namespaces.");
            var settingsPath = Path.Combine(Path.GetDirectoryName(pathName), name + "Settings.cs");
            var settingsTemplate = Path.Combine(Path.GetDirectoryName(resourceFile), "BootStepSettingsTemplate.cs.txt");
            if (File.Exists(pathName) || File.Exists(settingsPath)) throw new IOException("A step or settings script with this name already exists.");
            var step = Encode(File.ReadAllText(resourceFile).Replace("#SCRIPTNAME#", name));
            var settings = Encode(File.ReadAllText(settingsTemplate).Replace("#SCRIPTNAME#", name));
            BootDeclarationGuard.EnsureAvailable(name, resourceFile);
            // CreateNew protects existing scripts even if another writer wins after preflight.
            // Roll back only files opened by this action when either creation/write fails.
            var createdSettings = false;
            var createdStep = false;
            try {
                using (var settingsFile = new FileStream(settingsPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    createdSettings = true;
                    using (var stepFile = new FileStream(pathName, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                        createdStep = true;
                        settingsFile.Write(settings, 0, settings.Length);
                        stepFile.Write(step, 0, step.Length);
                    }
                }
            } catch {
                if (createdStep) File.Delete(pathName);
                if (createdSettings) File.Delete(settingsPath);
                throw;
            }
            AssetDatabase.Refresh();

            static byte[] Encode(string content) {
                return new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(content.TrimEnd('\r', '\n').Replace("\r\n", "\n").Replace("\n", "\r\n"))).ToArray();
            }
        }
    }
}