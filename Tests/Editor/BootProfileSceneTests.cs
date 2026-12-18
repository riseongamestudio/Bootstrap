using System.IO;
using System.Linq;
using NUnit.Framework;
using RiseOn.Bootstrap.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace RiseOn.Bootstrap.Tests {
    public class BootProfileSceneTests {
        private const string Folder = "Assets/BootProfileSceneTests";
        [Test] public void EditorUsesActiveSceneAndHonorsExplicitPlayModeStartSceneWithoutChangingIt() {
            var previous = EditorSceneManager.playModeStartScene;
            var active = SceneManager.GetActiveScene();
            var first = default(UnityEngine.SceneManagement.Scene); var second = default(UnityEngine.SceneManagement.Scene);
            Directory.CreateDirectory(Folder);
            try {
                first = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, string.IsNullOrEmpty(active.path) ? NewSceneMode.Single : NewSceneMode.Additive); EditorSceneManager.SaveScene(first, Folder + "/First.unity");
                second = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive); EditorSceneManager.SaveScene(second, Folder + "/Second.unity");
                EditorSceneManager.playModeStartScene = null; SceneManager.SetActiveScene(second);
                Assert.That(BootEditorSetup.InitialSceneGuid(), Is.EqualTo(AssetDatabase.AssetPathToGUID(second.path)));
                var start = AssetDatabase.LoadAssetAtPath<SceneAsset>(first.path); EditorSceneManager.playModeStartScene = start;
                Assert.That(BootEditorSetup.InitialSceneGuid(), Is.EqualTo(AssetDatabase.AssetPathToGUID(first.path)));
                Assert.That(EditorSceneManager.playModeStartScene, Is.SameAs(start));
            } finally {
                EditorSceneManager.playModeStartScene = previous;
                if (active.IsValid() && active.isLoaded) {
                    SceneManager.SetActiveScene(active);
                    if (first.IsValid()) EditorSceneManager.CloseScene(first, true); if (second.IsValid()) EditorSceneManager.CloseScene(second, true);
                } else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Folder);
            }
        }
        [Test] public void BuildBakesGuidToActualIndexWithoutWritingAuthoredSceneOrSettings() {
            var settings = BootSettings.Current; var original = settings.scenes.ToArray();
            var active = SceneManager.GetActiveScene(); var first = default(UnityEngine.SceneManagement.Scene); var second = default(UnityEngine.SceneManagement.Scene);
            Directory.CreateDirectory(Folder);
            try {
                first = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, string.IsNullOrEmpty(active.path) ? NewSceneMode.Single : NewSceneMode.Additive); EditorSceneManager.SaveScene(first, Folder + "/First.unity");
                second = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive); EditorSceneManager.SaveScene(second, Folder + "/Second.unity");
                settings.scenes.Clear(); settings.scenes.Add(new() { sceneGuid = AssetDatabase.AssetPathToGUID(first.path), profile = BootProfileId.Default.Guid });
                var firstBytes = File.ReadAllBytes(first.path); var secondBytes = File.ReadAllBytes(second.path);
                Assert.Throws<BuildFailedException>(() => BootProfileBuild.Prepare(new[] { second.path }));
                BootProfileBuild.Prepare(new[] { second.path, first.path }); BootProfileBuild.BakeScene(second);
                var mapping = second.GetRootGameObjects().SelectMany(root => root.GetComponents<BootSceneProfileMap>()).Single();
                Assert.That(mapping.indices, Is.EqualTo(new[] { 1 })); Assert.That(mapping.profiles, Is.EqualTo(new[] { BootProfileId.Default.Guid }));
                Assert.That(File.ReadAllBytes(first.path), Is.EqualTo(firstBytes)); Assert.That(File.ReadAllBytes(second.path), Is.EqualTo(secondBytes));
                Assert.That(settings.scenes[0].sceneGuid, Is.EqualTo(AssetDatabase.AssetPathToGUID(first.path)));
            } finally {
                settings.scenes.Clear(); settings.scenes.AddRange(original);
                if (active.IsValid() && active.isLoaded) {
                    SceneManager.SetActiveScene(active);
                    if (first.IsValid()) EditorSceneManager.CloseScene(first, true); if (second.IsValid()) EditorSceneManager.CloseScene(second, true);
                } else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Folder);
            }
        }
    }
}