using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RiseOn.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Bootstrap.Editor.Tests {
    public sealed class BootstrapActionsTests {
        Dictionary<string, byte[]> before;
        BootSettings owner;
        string authoring;
        bool persistent, dirty;
        readonly List<string> folders = new();

        [SetUp] public void SetUp() {
            owner = BootSettings.Current;
            authoring = EditorJsonUtility.ToJson(owner);
            persistent = AssetDatabase.Contains(owner); dirty = EditorUtility.IsDirty(owner);
            var paths = new List<string> { BootstrapAction.SettingsPath, BootProfilesFile.CodePath, BootProfilesFile.AssemblyPath, BootProfilesFile.MappingPath, BootProfilesFile.CheckpointPath };
            foreach (var output in paths.ToArray()) {
                var path = output;
                while (path.StartsWith("Assets/", StringComparison.Ordinal)) {
                    paths.Add(path + ".meta");
                    var directory = Path.GetDirectoryName(path).Replace('\\', '/');
                    if (!System.IO.Directory.Exists(directory) && !folders.Contains(directory)) folders.Add(directory);
                    path = directory;
                }
            }
            before = paths.Distinct().ToDictionary(path => path, path => File.Exists(path) ? File.ReadAllBytes(path) : null);
        }

        [TearDown] public void TearDown() {
            if (!persistent && AssetDatabase.Contains(owner)) AssetDatabase.DeleteAsset(BootstrapAction.SettingsPath);
            if (owner != null) {
                EditorJsonUtility.FromJsonOverwrite(authoring, owner);
                if (!dirty) EditorUtility.ClearDirty(owner);
            }
            foreach (var entry in before) {
                // Some outputs (notably Library/RiseOn/Bootstrap/Revert.json) have
                // no parent directory when Preview failed before Apply created it.
                // Deleting an absent file must not turn a test cleanup into a test
                // failure or touch any caller-owned input.
                if (entry.Value == null) {
                    if (File.Exists(entry.Key)) File.Delete(entry.Key);
                }
                else { System.IO.Directory.CreateDirectory(Path.GetDirectoryName(entry.Key)); File.WriteAllBytes(entry.Key, entry.Value); }
            }
            foreach (var directory in folders.OrderByDescending(path => path.Length))
                if (System.IO.Directory.Exists(directory) && !System.IO.Directory.EnumerateFileSystemEntries(directory).Any()) System.IO.Directory.Delete(directory);
            folders.Clear();
            if (!persistent) { BootSettings.Clear(); EditorJsonUtility.FromJsonOverwrite(authoring, BootSettings.Current); }
            AssetDatabase.Refresh();
        }

        static ICoreAction Registered(string id) {
            Assert.IsTrue(ProviderRegistry.TryGetAction(id, out var action));
            Assert.IsInstanceOf<ITypedCoreAction>(action); return action;
        }
        void Profiles() {
            BootSettingsProvider.CreateAsset();
            System.IO.Directory.CreateDirectory(BootProfilesFile.Directory);
            owner.profiles = new() { BootProfileSettings.Default(), new BootProfileSettings { id = "11111111111111111111111111111111", name = "HeadlessTest" } };
            owner.defaultProfile = BootProfileId.DefaultGuid; owner.scenes = new();
            File.Delete(BootProfilesFile.MappingPath); File.Delete(BootProfilesFile.CodePath); File.Delete(BootProfilesFile.AssemblyPath);
        }

        [Test] public void DiscoveryRegistersTypedHeadlessMutationActions() {
            var create = Registered(BootstrapAction.Create);
            var apply = Registered(BootstrapAction.ApplyProfiles);
            Assert.IsTrue(create.Descriptor.headless); Assert.IsTrue(apply.Descriptor.headless);
            Assert.IsTrue(create.Descriptor.requiresRequestId); Assert.IsTrue(apply.Descriptor.requiresRequestId);
            Assert.AreEqual(ActionKind.Mutation, apply.Descriptor.kind);
            Assert.AreEqual("{}", create.Descriptor.inputSchema);
            Assert.AreEqual("{}", apply.Descriptor.inputSchema);
        }

        [TestCase(BootstrapAction.Create, "{\"unknown\":true}")]
        [TestCase(BootstrapAction.ApplyProfiles, "{\"refactorCallers\":\"true\"}")]
        [TestCase(BootstrapAction.ApplyProfiles, "{\"refactorCallers\":true,\"refactorCallers\":false}")]
        public void StrictInputRejectsAnyUndeclaredFields(string id, string input) {
            Assert.Throws<ArgumentException>(() => Registered(id).Preview(input));
        }

        [Test] public void CreatePreviewDoesNotWriteAndCreateIsIdempotent() {
            var action = Registered(BootstrapAction.Create);
            var plan = action.Preview("{}");
            foreach (var entry in before) Assert.That(File.Exists(entry.Key) ? File.ReadAllBytes(entry.Key) : null, Is.EqualTo(entry.Value), entry.Key);
            Assert.AreEqual(!persistent, plan.changes.Any(change => change.path == BootstrapAction.SettingsPath));
            var result = action.Apply(plan, plan.revision);
            Assert.AreEqual(persistent ? "noOp" : "applied", result.status);
            Assert.IsTrue(AssetDatabase.Contains(BootSettings.Current));
            var again = action.Preview("{}");
            Assert.IsEmpty(again.changes); Assert.AreEqual("noOp", action.Apply(again, again.revision).status);
        }

        [Test] public void CreateRejectsOccupiedPathWithoutReplacingBytes() {
            if (persistent || File.Exists(BootstrapAction.SettingsPath)) Assert.Ignore("Requires a project without persisted Bootstrap settings.");
            System.IO.Directory.CreateDirectory(BootstrapAction.SettingsDirectory);
            File.WriteAllText(BootstrapAction.SettingsPath, "occupied");
            Assert.Throws<InvalidOperationException>(() => Registered(BootstrapAction.Create).Preview("{}"));
            Assert.AreEqual("occupied", File.ReadAllText(BootstrapAction.SettingsPath));
        }

        [Test] public void DuplicateSettingsOwnersAreRejectedBeforeMutation() {
            BootSettingsProvider.CreateAsset();
            var folder = "Assets/BootstrapActionDuplicate-" + Guid.NewGuid().ToString("N");
            var duplicate = ScriptableObject.CreateInstance<BootSettings>();
            try {
                System.IO.Directory.CreateDirectory(folder + "/Resources"); AssetDatabase.Refresh();
                AssetDatabase.CreateAsset(duplicate, folder + "/Resources/" + BootSettings.ResourcePath + ".asset");
                Assert.Throws<InvalidOperationException>(() => Registered(BootstrapAction.Create).Preview("{}"));
                Assert.Throws<InvalidOperationException>(() => Registered(BootstrapAction.ApplyProfiles).Preview("{}"));
            } finally { AssetDatabase.DeleteAsset(folder); if (duplicate != null) UnityEngine.Object.DestroyImmediate(duplicate); }
        }

        [Test] public void ApplyPreviewListsProductionArtifactsAndChangesNoFiles() {
            Profiles(); var action = Registered(BootstrapAction.ApplyProfiles);
            var checkpoint = File.Exists(BootProfilesFile.CheckpointPath) ? File.ReadAllBytes(BootProfilesFile.CheckpointPath) : null;
            var plan = action.Preview("{}");
            foreach (var path in new[] { BootProfilesFile.CodePath, BootProfilesFile.AssemblyPath, BootProfilesFile.MappingPath, BootProfilesFile.CheckpointPath })
                Assert.That(plan.changes.Any(change => change.path == path), Is.True, path);
            Assert.IsFalse(File.Exists(BootProfilesFile.CodePath));
            Assert.That(File.Exists(BootProfilesFile.CheckpointPath) ? File.ReadAllBytes(BootProfilesFile.CheckpointPath) : null, Is.EqualTo(checkpoint));
            Assert.IsTrue(plan.requiresRecompile);
        }

        [Test] public void ApplyUsesProductionBytesAndFreshRetryIsNoOpWithoutCheckpointRewrite() {
            Profiles(); var action = Registered(BootstrapAction.ApplyProfiles); var plan = action.Preview("{}");
            Assert.AreEqual("applied", action.Apply(plan, plan.revision).status);
            foreach (var output in BootProfilesFile.Outputs(BootProfilesFile.Current())) Assert.That(File.ReadAllBytes(output.Key), Is.EqualTo(output.Value), output.Key);
            var paths = new[] { BootProfilesFile.CodePath, BootProfilesFile.AssemblyPath, BootProfilesFile.MappingPath, BootProfilesFile.CheckpointPath };
            var times = paths.ToDictionary(path => path, File.GetLastWriteTimeUtc);
            var next = action.Preview("{}"); Assert.IsEmpty(next.changes); Assert.IsFalse(next.requiresRecompile);
            Assert.AreEqual("noOp", action.Apply(next, next.revision).status);
            foreach (var path in paths) Assert.AreEqual(times[path], File.GetLastWriteTimeUtc(path), path);
        }

        [Test] public void StaleRevisionWrongActionAndTamperedPreparationDoNotWrite() {
            Profiles(); var action = Registered(BootstrapAction.ApplyProfiles);
            var plan = action.Preview("{}");
            Assert.AreEqual("stalePlan", action.Apply(plan, "wrong").status);
            plan.actionId = BootstrapAction.Create;
            Assert.AreEqual("stalePlan", action.Apply(plan, plan.revision).status);
            plan.actionId = BootstrapAction.ApplyProfiles; plan.preparationJson = "tampered";
            Assert.AreEqual("stalePlan", action.Apply(plan, plan.revision).status);
            Assert.IsFalse(File.Exists(BootProfilesFile.CodePath));
        }

        [Test] public void ModifiedPreviewFileListCannotAuthorizeUnreviewedWrites() {
            Profiles(); var action = Registered(BootstrapAction.ApplyProfiles); var plan = action.Preview("{}");
            plan.changes.RemoveAt(0);
            Assert.AreEqual("stalePlan", action.Apply(plan, plan.revision).status);
            Assert.IsFalse(File.Exists(BootProfilesFile.CodePath));
        }

        [Test] public void UnsavedAuthoringAndLocalCheckpointInvalidatePreview() {
            Profiles(); var action = Registered(BootstrapAction.ApplyProfiles);
            var plan = action.Preview("{}");
            owner.profiles[1].name = "EditedAfterPreview";
            Assert.AreEqual("stalePlan", action.Apply(plan, plan.revision).status);
            var next = action.Preview("{}");
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(BootProfilesFile.CheckpointPath));
            File.WriteAllText(BootProfilesFile.CheckpointPath, "changed after preview");
            Assert.AreEqual("stalePlan", action.Apply(next, next.revision).status);
            Assert.IsFalse(File.Exists(BootProfilesFile.CodePath));
        }

        [Test] public void SameLengthSameTimestampArtifactEditInvalidatesPreview() {
            Profiles(); var action = Registered(BootstrapAction.ApplyProfiles);
            File.WriteAllText(BootProfilesFile.CodePath, "before");
            var time = File.GetLastWriteTimeUtc(BootProfilesFile.CodePath);
            var plan = action.Preview("{}");
            File.WriteAllText(BootProfilesFile.CodePath, "edited"); File.SetLastWriteTimeUtc(BootProfilesFile.CodePath, time);
            Assert.AreEqual("stalePlan", action.Apply(plan, plan.revision).status);
            Assert.AreEqual("edited", File.ReadAllText(BootProfilesFile.CodePath));
        }

        [Test] public void RenamesRequireProductionRefactorBeforeAnyInteractiveAnalysisOrWrites() {
            Profiles();
            File.WriteAllText(BootProfilesFile.MappingPath, "{\"names\":[{\"guid\":\"" + owner.profiles[1].id + "\",\"name\":\"PreviousName\"}]}");
            var error = Assert.Throws<InvalidOperationException>(() => Registered(BootstrapAction.ApplyProfiles).Preview("{}"));
            StringAssert.Contains("production refactor workflow", error.Message);
            Assert.IsFalse(File.Exists(BootProfilesFile.CodePath));
        }

        [Test] public void RemovalsAreRejectedBeforeInteractiveUsageAnalysis() {
            Profiles();
            File.WriteAllText(BootProfilesFile.MappingPath, "{\"names\":[{\"guid\":\"22222222222222222222222222222222\",\"name\":\"RemovedName\"}]}");
            var error = Assert.Throws<InvalidOperationException>(() => Registered(BootstrapAction.ApplyProfiles).Preview("{}"));
            StringAssert.Contains("production refactor workflow", error.Message);
            Assert.IsFalse(File.Exists(BootProfilesFile.CodePath));
        }
    }
}
