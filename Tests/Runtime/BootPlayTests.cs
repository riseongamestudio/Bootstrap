using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RiseOn.Bootstrap.Tests {
    [PrebuildSetup("RiseOn.Bootstrap.Testing.BootTestSetup")]
    public class BootPlayTests {
        [UnityTest] public IEnumerator TestMarkerPreventsAutomaticAppSession() {
            yield return null;
            Assert.That(BootstrapSdk.Snapshot, Is.Null);
            Assert.That(BootstrapSdk.LoopCount(), Is.Zero);
            var scene = SceneManager.CreateScene("Boot test additive scene");
            yield return null; Assert.That(BootstrapSdk.Snapshot, Is.Null);
            yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}