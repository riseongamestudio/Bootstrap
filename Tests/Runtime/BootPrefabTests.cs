using Cysharp.Threading.Tasks;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace RiseOn.Bootstrap.Tests {
    [PrebuildSetup("RiseOn.Bootstrap.Testing.BootTestSetup")]
    public class BootPrefabTests {
        [UnityTest] public IEnumerator CancellationDestroysUncooperativeCustomViewAndKeepsPanelAsset() {
            var prefab = new GameObject("Fixture prefab", typeof(UIDocument), typeof(PrefabDecisionFixture));
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.sortingOrder = 42;
            prefab.GetComponent<UIDocument>().panelSettings = panel;
            using var cancel = new CancellationTokenSource();
            using var host = new PrefabBootWindow(prefab.GetComponent<PrefabDecisionFixture>(), 31234);
            try {
                var request = new BootDecisionRequest { Revision = 4 };
                var task = host.ShowAsync(request, cancel.Token).AsTask();
                yield return null;
                var instance = GameObject.Find("Bootstrap Decision View").GetComponentInChildren<PrefabDecisionFixture>();
                Assert.That(instance.Request, Is.SameAs(request));
                Assert.That(instance.Document.panelSettings, Is.Not.SameAs(panel));
                Assert.That(instance.Document.panelSettings.sortingOrder, Is.EqualTo(31234));
                Assert.That(panel.sortingOrder, Is.EqualTo(42));
                Assert.That(EventSystem.current, Is.Null);
                var ownedPanel = instance.Document.panelSettings;
                cancel.Cancel();
                var deadline = Time.realtimeSinceStartupAsDouble + 5;
                while (!task.IsCompleted && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                yield return null;
                Assert.That(task.Exception?.InnerException, Is.InstanceOf<System.OperationCanceledException>());
                Assert.That(instance == null, Is.True);
                Assert.That(ownedPanel == null, Is.True);
                Assert.That(panel != null, Is.True);
                Assert.That(GameObject.Find("Bootstrap Decision View"), Is.Null);
            } finally { Object.Destroy(prefab); Object.Destroy(panel); cancel.Cancel(); }
            yield return null;
        }

        [UnityTest] public IEnumerator ResultDestroysViewAndSessionDisposalCancelsOpenView() {
            var prefab = new GameObject("Fixture prefab", typeof(UIDocument), typeof(PrefabDecisionFixture));
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            prefab.GetComponent<UIDocument>().panelSettings = panel;
            var host = new PrefabBootWindow(prefab.GetComponent<PrefabDecisionFixture>(), 32100);
            try {
                var first = host.ShowAsync(new BootDecisionRequest(), CancellationToken.None).AsTask();
                GameObject.Find("Bootstrap Decision View").GetComponentInChildren<PrefabDecisionFixture>().Answer.SetResult(BootAction.Skip);
                while (!first.IsCompleted) yield return null;
                yield return null;
                Assert.That(first.Result, Is.EqualTo(BootAction.Skip));
                Assert.That(GameObject.Find("Bootstrap Decision View"), Is.Null);
                var next = host.ShowAsync(new BootDecisionRequest(), CancellationToken.None).AsTask();
                host.Dispose();
                while (!next.IsCompleted) yield return null;
                yield return null;
                Assert.That(next.Exception?.InnerException, Is.InstanceOf<System.OperationCanceledException>());
                Assert.That(GameObject.Find("Bootstrap Decision View"), Is.Null);
            } finally { Object.Destroy(prefab); Object.Destroy(panel); }
            yield return null;
        }
    }
    public class PrefabDecisionFixture : BootDecisionView {
        internal BootDecisionRequest Request;
        internal readonly TaskCompletionSource<BootAction> Answer = new();
        public override UniTask<BootAction> ShowAsync(BootDecisionRequest request, CancellationToken token) { Request = request; return Answer.Task.AsUniTask(); }
    }
}