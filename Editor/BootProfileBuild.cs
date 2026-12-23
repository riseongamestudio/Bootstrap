using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseOn.Bootstrap.Editor {
    internal sealed class BootProfileBuild : BuildPlayerProcessor, IProcessSceneWithReport {
        private static string firstScene;
        private static int[] indices;
        private static string[] profiles;
        public override int callbackOrder => 0;
        public override void PrepareForBuild(BuildPlayerContext context) { Prepare(context.BuildPlayerOptions.scenes); }
        internal static void Prepare(string[] scenes) {
            if (scenes.Length is 0) throw new BuildFailedException("Bootstrap: this build has no scenes. Add one in File > Build Profiles.");
            firstScene = scenes[0];
            var bindings = BootSettings.Current.scenes;
            indices = bindings.Select(binding => Array.IndexOf(scenes, AssetDatabase.GUIDToAssetPath(binding.sceneGuid))).ToArray();
            if (indices.Any(index => index < 0)) throw new BuildFailedException("Bootstrap: a scene bound to a boot profile is not in this build. Add the scene in File > Build Profiles, or remove its binding in Project Settings > RiseOn > Bootstrap.");
            profiles = bindings.Select(binding => binding.profile).ToArray();
        }
        public void OnProcessScene(UnityEngine.SceneManagement.Scene scene, BuildReport report) {
            if (report == null || scene.path != firstScene) return;
            BakeScene(scene);
        }
        internal static void BakeScene(UnityEngine.SceneManagement.Scene scene) {
            var root = new GameObject("Boot scene profiles") { hideFlags = HideFlags.HideInHierarchy };
            SceneManager.MoveGameObjectToScene(root, scene);
            var mapping = root.AddComponent<BootSceneProfileMap>();
            mapping.indices = indices.ToArray(); mapping.profiles = profiles.ToArray(); mapping.hasAddressables = HasAddressables();
        }
        internal static bool HasAddressables() { return EditorBuildSettings.TryGetConfigObject("com.unity.addressableassets", out UnityEngine.Object _); }
    }
}