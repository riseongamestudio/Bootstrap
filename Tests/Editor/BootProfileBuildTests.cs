using System.Linq;
using NUnit.Framework;
using RiseOn.Bootstrap.Editor;
using UnityEditor.Build;

namespace RiseOn.Bootstrap.Tests {
    public class BootProfileBuildTests {
        [Test] public void EmptyBuildCannotProduceAnInitialSceneMapping() {
            Assert.Throws<BuildFailedException>(() => BootProfileBuild.Prepare(System.Array.Empty<string>()));
        }
        [Test] public void PlayerMappingResolvesActualIndicesAndUnassignedDefault() {
            BootSettings.Clear();
            var settings = BootSettings.Current;
            try {
                var custom = new BootProfileSettings(); settings.profiles.Add(custom);
                BootSettings.InstallSceneProfiles(new[] { 2 }, new[] { custom.id });
                Assert.That(settings.ResolveScene(2).Guid, Is.EqualTo(custom.id));
                Assert.That(settings.ResolveScene(0), Is.EqualTo(BootProfileId.Default));
                Assert.DoesNotThrow(() => BootSettings.InstallSceneProfiles(new[] { 2 }, new[] { custom.id }));
                Assert.Throws<System.InvalidOperationException>(() => BootSettings.InstallSceneProfiles(new[] { 2 }, new[] { BootProfileId.Default.Guid }));
                Assert.That(settings.ResolveScene(2).Guid, Is.EqualTo(custom.id));
            } finally { settings.profiles.RemoveAt(settings.profiles.Count - 1); BootSettings.Clear(); }
        }
    }
}