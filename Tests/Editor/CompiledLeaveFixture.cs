using UnityEditor;

namespace RiseOn.Bootstrap.Editor.Tests {
    // Test-runner fixture used when the generated BootProfiles API must already
    // be compiled before the leave/rename checks execute. Persist the matching
    // settings asset as well as the generated files so a domain reload cannot
    // recreate a default-only owner and make the editor provider ask for input.
    public static class CompiledLeaveFixture {
        public static void Prepare() {
            var owner = RiseOn.Bootstrap.Editor.BootSettings.Current;
            if (!AssetDatabase.Contains(owner)) RiseOn.Bootstrap.Editor.BootSettingsProvider.CreateAsset();
            owner.profiles = new() {
                BootProfileSettings.Default(),
                new BootProfileSettings { name = "UnusedLeaveProfile" }
            };
            owner.defaultProfile = owner.profiles[0].id;
            owner.scenes = new();
            EditorUtility.SetDirty(owner);
            AssetDatabase.SaveAssetIfDirty(owner);
            RiseOn.Bootstrap.Editor.BootProfilesFile.Apply();
            AssetDatabase.SaveAssets();
        }
    }
}
