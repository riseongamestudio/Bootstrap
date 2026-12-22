#if UNITY_EDITOR
using Cysharp.Threading.Tasks;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using RiseOn.Bootstrap.Testing;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace RiseOn.Bootstrap.Tests {
    [PrebuildSetup("RiseOn.Bootstrap.Testing.BootTestSetup")]
    public class BootOverlayRevisionTests {
        internal enum Stage { Run }
        internal class FirstStep : BootStep {
            private readonly BootStepSettings settings = new();
            internal Task<BootResult> result;
            internal int runs;
            internal FirstStep() { settings.Stages.Add(new("Run", "Starting")); }
            public override BootStepSettings CreateDefaults() { return settings; }
            public override bool CanRetry => true;
            public override void Declare(BootDeclaration declaration) { declaration.Stages<Stage>(); }
            public override UniTask<BootResult> ExecuteAsync(BootContext context, CancellationToken token) { runs++; return result.AsUniTask(); }
        }
        internal class SecondStep : FirstStep { }
        internal class Window : IBootDecisionWindow {
            public UniTask<BootAction> ShowAsync(BootDecisionRequest request, CancellationToken token) { return BootEditorOverlay.Show(request, token); }
        }

        [UnityTest] public IEnumerator GroupRevisionKeepsReplacementOverlayInputAlive() { return CheckGroup(false); }
        [UnityTest] public IEnumerator GroupRevisionPreservesSceneOwnedInput() { return CheckGroup(true); }

        [UnityTest] public IEnumerator CancellationDuringClickDoesNotReleaseReplacementInput() {
            Assert.That(EventSystem.current, Is.Null);
            using var old = new CancellationTokenSource();
            using var replacement = new CancellationTokenSource();
            var task = BootEditorOverlay.Show(Request(), old.Token).AsTask();
            for (var i = 0; i < 3; i++) yield return null;
            Submit();
            old.Cancel();
            var next = BootEditorOverlay.Show(Request(), replacement.Token).AsTask();
            for (var i = 0; i < 4; i++) yield return null;
            Assert.That(task.Exception?.InnerException, Is.InstanceOf<System.OperationCanceledException>());
            Assert.That(Object.FindObjectsByType<EventSystem>().Length, Is.Zero);
            Submit();
            var deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (!next.IsCompleted && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(next.IsCompletedSuccessfully, Is.True);
            replacement.Cancel();
            for (var i = 0; i < 3; i++) yield return null;
            Assert.That(EventSystem.current, Is.Null);
            Assert.That(GameObject.Find("Bootstrap dialog input"), Is.Null);
        }

        [UnityTearDown] public IEnumerator Cleanup() {
            // Let cancellation callbacks run before removing a failed test's objects.
            yield return null;
            foreach (var root in Object.FindObjectsByType<GameObject>().Where(x => x.name is "Bootstrap Native dialog (Editor)" or "Bootstrap dialog input" or "Scene dialog input")) Object.Destroy(root);
            yield return null;
        }

        private static IEnumerator CheckGroup(bool sceneInput) {
            Assert.That(EventSystem.current, Is.Null, "Start without a preexisting EventSystem.");
            // Only ownership is under test; a legacy input module would require the old Input backend.
            var scene = sceneInput ? new GameObject("Scene dialog input", typeof(EventSystem)) : null;
            if (scene != null) scene.name = "Scene dialog input";
            BootCatalog.RegisterStages(new[] { Stage.Run }, new[] { "Run" });
            var failure = BootResult.Failed(new BootFailure("OverlayTest", "Shared", "Run", "Unavailable", "Try again", new[] { BootAction.Retry }, group: "SharedRoot"));
            var gate = new TaskCompletionSource<BootResult>();
            var first = new FirstStep { result = Task.FromResult(failure) };
            var second = new SecondStep { result = gate.Task };
            using var run = new BootHarness(new Window(), first, second);
            run.Start(); run.Tick();
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .* OverlayTest/Shared"));
            // A step's result reaches the session on a later frame, so tick until its decision is shown.
            for (var i = 0; i < 60 && run.Snapshot.Decision == null; i++) { run.Tick(); yield return null; }
            var old = run.Snapshot.Decision;
            Assert.That(old, Is.Not.Null);
            for (var i = 0; i < 3; i++) yield return null;
            var input = EventSystem.current;
            Assert.That(input, sceneInput ? Is.Not.Null : Is.Null);
            gate.SetResult(failure);
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .* OverlayTest/Shared"));
            for (var i = 0; i < 60 && run.Snapshot.Decision?.AffectedSteps.Count is not 2; i++) { run.Tick(); yield return null; }
            Assert.That(run.Snapshot.Decision, Is.Not.Null);
            Assert.That(run.Snapshot.Decision.Revision, Is.GreaterThan(old.Revision));
            Assert.That(run.Snapshot.Decision.AffectedSteps.Count, Is.EqualTo(2));
            Assert.That(run.Answer(old, BootAction.Retry), Is.False);
            for (var i = 0; i < 4; i++) yield return null;
            Assert.That(Object.FindObjectsByType<UIDocument>().Count(x => x.name is "Bootstrap Native dialog (Editor)"), Is.EqualTo(1));
            Assert.That(EventSystem.current, Is.SameAs(input), "Replacement must retain the input it borrowed.");
            Assert.That(Object.FindObjectsByType<EventSystem>().Length, Is.EqualTo(sceneInput ? 1 : 0));
            first.result = second.result = Task.FromResult(BootResult.Succeeded());
            Submit();
            var deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (!run.Completed.IsCompleted && Time.realtimeSinceStartupAsDouble < deadline) { run.Tick(); yield return null; }
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True, "The replacement dialog must recover both roots through UI input.");
            Assert.That(first.runs, Is.EqualTo(2));
            Assert.That(second.runs, Is.EqualTo(2));
            for (var i = 0; i < 3; i++) yield return null;
            Assert.That(GameObject.Find("Bootstrap Native dialog (Editor)"), Is.Null);
            Assert.That(GameObject.Find("Bootstrap dialog input"), Is.Null);
            Assert.That(EventSystem.current, sceneInput ? Is.SameAs(input) : Is.Null);
        }

        private static void Submit() {
            var root = GameObject.Find("Bootstrap Native dialog (Editor)");
            var button = root.GetComponent<UIDocument>().rootVisualElement.Q<Button>();
            Assert.That(button, Is.Not.Null);
            button.Focus();
            using var submit = NavigationSubmitEvent.GetPooled();
            button.SendEvent(submit);
        }

        private static BootDecisionRequest Request() {
            return new BootDecisionRequest { Session = 1, Attempt = 1, Failure = 1, Revision = 1, Step = "Fixture", Group = "Fixture", Title = "Startup error", Message = "Try again.", Choices = new[] { new BootDecisionChoice(BootAction.Retry, "Retry") } };
        }
    }
}
#endif