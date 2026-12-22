#if UNITY_EDITOR
using Cysharp.Threading.Tasks;
using System.Collections;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace RiseOn.Bootstrap.Tests {
    [PrebuildSetup("RiseOn.Bootstrap.Testing.BootTestSetup")]
    public class BootOverlayTests {
        [UnityTest] public IEnumerator AndroidLight() { return Check(false, false); }
        [UnityTest] public IEnumerator AndroidDark() { return Check(false, true); }
        [UnityTest] public IEnumerator IOSLight() { return Check(true, false); }
        [UnityTest] public IEnumerator IOSDark() { return Check(true, true); }

        [UnityTest] public IEnumerator CancellationRemovesTheOverlayWithoutSelectingAnAction() {
            using var cancel = new CancellationTokenSource();
            var task = BootEditorOverlay.Show(Request(), cancel.Token).AsTask();
            yield return null;
            cancel.Cancel();
            var deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (!task.IsCompleted && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            yield return null;
            Assert.That(task.Exception?.InnerException, Is.InstanceOf<System.OperationCanceledException>());
            Assert.That(GameObject.Find("Bootstrap Native dialog (Editor)"), Is.Null);
            Assert.That(EventSystem.current, Is.Null);
        }

        [UnityTest] public IEnumerator ThemeChangesWhileOpenAndPanelOrderComesFromSettings() {
            var settings = BootSettings.Session;
            var previous = settings.decisionSortingOrder;
            using var cancel = new CancellationTokenSource();
            try {
                settings.decisionSortingOrder = 31421;
                var dark = false;
                var task = BootEditorOverlay.Show(Request(), cancel.Token, false, () => dark).AsTask();
                yield return null;
                var document = GameObject.Find("Bootstrap Native dialog (Editor)").GetComponent<UIDocument>();
                Assert.That(document.panelSettings.sortingOrder, Is.EqualTo(31421));
                Assert.That(document.rootVisualElement.ClassListContains("boot-light"), Is.True);
                dark = true;
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(document.rootVisualElement.ClassListContains("boot-dark"), Is.True);
                Assert.That(document.rootVisualElement.ClassListContains("boot-light"), Is.False);
                cancel.Cancel();
                while (!task.IsCompleted) yield return null;
                yield return null;
            } finally { settings.decisionSortingOrder = previous; cancel.Cancel(); }
        }

        private static IEnumerator Check(bool ios, bool dark) {
            using var cancel = new CancellationTokenSource();
            var oldScale = Time.timeScale;
            Time.timeScale = 0;
            try {
                var task = BootEditorOverlay.Show(Request(), cancel.Token, ios, () => dark).AsTask();
                for (var i = 0; i < 3; i++) yield return null;
                var root = GameObject.Find("Bootstrap Native dialog (Editor)");
                Assert.That(root, Is.Not.Null);
                Assert.That(root.GetComponent<Canvas>(), Is.Null);
                Assert.That(EventSystem.current, Is.Null);
                var document = root.GetComponent<UIDocument>();
                Assert.That(document.panelSettings.sortingOrder, Is.EqualTo(BootSettings.Session.decisionSortingOrder));
                var overlay = document.rootVisualElement;
                Assert.That(overlay.ClassListContains(dark ? "boot-dark" : "boot-light"), Is.True);
                var card = overlay.Q<VisualElement>(ios ? "iOS Alert" : "Android Alert");
                Assert.That(card, Is.Not.Null);
                Assert.That(card.style.width.value.value, Is.EqualTo(ios ? 280 : 320));
                var button = overlay.Q<Button>();
                Assert.That(button.text, Is.EqualTo("Retry"));
                using (var submit = NavigationSubmitEvent.GetPooled()) button.SendEvent(submit);
                using (var submit = NavigationSubmitEvent.GetPooled()) button.SendEvent(submit);
                var deadline = Time.realtimeSinceStartupAsDouble + 5;
                while (!task.IsCompleted && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.That(task.IsCompletedSuccessfully, Is.True);
                Assert.That(task.Result, Is.EqualTo(BootAction.Retry));
                yield return null;
                Assert.That(GameObject.Find("Bootstrap Native dialog (Editor)"), Is.Null);
            } finally { cancel.Cancel(); Time.timeScale = oldScale; }
        }
        private static BootDecisionRequest Request() {
            return new BootDecisionRequest { Session = 1, Attempt = 1, Failure = 1, Revision = 1, Step = "Fixture", Group = "Fixture", Title = "Startup error", Message = "Check your connection and try again.", Choices = new[] { new BootDecisionChoice(BootAction.Retry, "Retry") } };
        }
    }
}
#endif