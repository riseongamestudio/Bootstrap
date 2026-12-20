using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RiseOn.Bootstrap.Editor;
using UnityEngine;

namespace RiseOn.Bootstrap.Tests {
    public class BootProfileLeaveTests {
        [TestCase("add", true)] [TestCase("add", false)]
        [TestCase("remove", true)] [TestCase("remove", false)]
        [TestCase("rename", true)] [TestCase("rename", false)]
        [TestCase("invalid", false)]
        public void LeavingPendingKeysOffersApplyOrDiscard(string edit, bool apply) {
            var owner = BootSettings.Current;
            var profiles = owner.profiles;
            var files = new[] { BootProfilesFile.MappingPath, BootProfilesFile.CodePath, BootProfilesFile.Directory + "/RiseOn.Bootstrap.Generated.asmdef", "Library/RiseOn/Bootstrap/Revert.json" };
            var before = files.ToDictionary(path => path, path => File.Exists(path) ? File.ReadAllBytes(path) : null);
            var keep = BootProfileSettings.Default();
            var removed = new BootProfileSettings { name = "UnusedLeaveProfile" };
            var previousDefault = owner.defaultProfile;
            var scenes = owner.scenes;
            try {
                owner.profiles = new() { keep, removed };
                owner.defaultProfile = keep.id; owner.scenes = new();
                File.WriteAllText(BootProfilesFile.MappingPath, "{\"names\":[{\"guid\":\"" + keep.id + "\",\"name\":\"Default\"},{\"guid\":\"" + removed.id + "\",\"name\":\"UnusedLeaveProfile\"}]}");
                BootProfilesFile.Apply();
                var appliedFiles = files.ToDictionary(path => path, path => File.Exists(path) ? File.ReadAllBytes(path) : null);
                if (edit is "add") owner.profiles.Add(new() { name = "AddedLeaveProfile" });
                if (edit is "remove") owner.profiles.Remove(removed);
                if (edit is "rename") removed.name = "RenamedLeaveProfile";
                if (edit is "invalid") removed.name = "invalid name";
                keep.steps.Add(new() { id = "retained-schedule", settings = new() { Weight = 23 } });
                Assert.That(BootProfilesFile.Pending(), Is.True);
                var asked = false;
                BootSettingsProvider.Leave((title, message, accept, cancel) => {
                    asked = true;
                    Assert.That(message, Does.Contain("Removed profiles return with default schedules"));
                    Assert.That(message, Does.Contain("scene bindings, and scripts stay unchanged"));
                    Assert.That(edit is "invalid" ? accept : cancel, Is.EqualTo("Discard key edits"));
                    return edit is "invalid" || apply;
                });
                Assert.That(asked, Is.True);
                Assert.That(owner.profiles.First(x => x.id == keep.id), Is.SameAs(keep));
                Assert.That(keep.steps.Single().settings.Weight, Is.EqualTo(23));
                if (apply) {
                    Assert.That(BootProfilesFile.Pending(), Is.False);
                    if (edit is "add") Assert.That(BootProfilesFile.Applied().Any(x => x.name is "AddedLeaveProfile"), Is.True);
                    if (edit is "remove") Assert.That(BootProfilesFile.Applied().Any(x => x.guid == removed.id), Is.False);
                    if (edit is "rename") Assert.That(BootProfilesFile.Applied().Single(x => x.guid == removed.id).name, Is.EqualTo("RenamedLeaveProfile"));
                } else {
                    Assert.That(BootProfilesFile.Pending(), Is.False);
                    Assert.That(owner.profiles.Select(x => x.name), Is.EqualTo(new[] { "Default", "UnusedLeaveProfile" }));
                    foreach (var path in files) Assert.That(File.Exists(path) ? File.ReadAllBytes(path) : null, Is.EqualTo(appliedFiles[path]), path);
                }
            } finally {
                owner.profiles = profiles; owner.defaultProfile = previousDefault; owner.scenes = scenes;
                foreach (var path in files) {
                    if (before[path] == null) {
                        if (File.Exists(path)) File.Delete(path);
                    }
                    else { System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, before[path]); }
                }
                UnityEditor.EditorUtility.SetDirty(owner);
                UnityEditor.AssetDatabase.Refresh();
            }
        }
        [Test] public void DiscardBoundAdditionFailsBeforeChangingAnyProfile() {
            var owner = BootSettings.Current; var profiles = owner.profiles; var previousDefault = owner.defaultProfile;
            var mapping = File.Exists(BootProfilesFile.MappingPath) ? File.ReadAllBytes(BootProfilesFile.MappingPath) : null;
            var added = new BootProfileSettings { name = "BoundAddition" };
            try {
                File.Delete(BootProfilesFile.MappingPath);
                var keep = BootProfileSettings.Default(); owner.profiles = new() { keep, added }; owner.defaultProfile = added.id;
                Assert.Throws<InvalidOperationException>(() => BootProfilesFile.DiscardKeys());
                Assert.That(owner.profiles, Is.EqualTo(new[] { keep, added }));
                Assert.That(owner.defaultProfile, Is.EqualTo(added.id));
            } finally {
                owner.profiles = profiles; owner.defaultProfile = previousDefault;
                if (mapping != null) File.WriteAllBytes(BootProfilesFile.MappingPath, mapping);
            }
        }
    }
}
