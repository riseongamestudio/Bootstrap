using System;
using System.IO;
using System.Linq;
using UnityEditor;

namespace RiseOn.Bootstrap.Editor.Tests {
    // Test-runner fixture used when the generated BootProfiles API must already
    // be compiled before the leave/rename checks execute. Persist the matching
    // settings asset as well as the generated files so a domain reload cannot
    // recreate a default-only owner and make the editor provider ask for input.
    public static class CompiledLeaveFixture {
        public static void Prepare() {
            const string marker = "ProjectSettings/BootstrapLeaveFixture.txt";
            if (!ApplicationIsFixture()) throw new InvalidOperationException("A dedicated Bootstrap test project is required.");
            var owner = BootSettings.Current;
            if (AssetDatabase.Contains(owner)) throw new InvalidOperationException("Refusing to replace existing Bootstrap settings.");
            var applied = BootProfilesFile.Applied();
            if (applied.Any(item => item.name is not ("Default" or "UnusedLeaveProfile")))
                throw new InvalidOperationException("Unexpected authored profiles in the test project.");
            var unused = new BootProfileSettings { name = "UnusedLeaveProfile" };
            var previous = applied.SingleOrDefault(item => item.name == unused.name);
            if (previous != null) unused.id = previous.guid;
            BootSettingsProvider.CreateAsset();
            owner.profiles = new() { BootProfileSettings.Default(), unused };
            owner.defaultProfile = owner.profiles[0].id;
            owner.scenes = new();
            EditorUtility.SetDirty(owner);
            AssetDatabase.SaveAssetIfDirty(owner);
            BootProfilesFile.Apply();
            if (BootProfilesFile.Pending()) throw new InvalidOperationException("The compiled fixture does not match settings.");

            bool ApplicationIsFixture() => UnityEngine.Application.isBatchMode && File.Exists(marker)
                && string.Equals(Path.GetFullPath(File.ReadAllText(marker).Trim()), Path.GetFullPath("."), StringComparison.OrdinalIgnoreCase);
        }
    }
}