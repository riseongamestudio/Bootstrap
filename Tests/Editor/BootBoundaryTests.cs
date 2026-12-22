using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using RiseOn.Bootstrap.Testing;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Bootstrap.Tests {
    [PrebuildSetup(typeof(BootTestSetup))]
    public class BootBoundaryTests {
        [Test] public void GeneratedTestStageMetadataIsAvailableWithoutProductionRegistration() {
            var declaration = new BootDeclaration();
            declaration.Stages<TestStage>();
            Assert.That(declaration.stages.Count, Is.EqualTo(2));
            Assert.That(BootCatalog.editor.Keys.Any(x => x.Contains("FakeStep")), Is.False);
        }

        [Test] public void CatalogResetDoesNotInvokeUnconstructedFactories() {
            var constructed = 0;
            BootCatalog.Register("Reset:DeferredFactory", () => { constructed++; return new FakeStep(); }, false);
            BootCatalog.Reset();
            Assert.That(constructed, Is.Zero);
        }

        [Test] public void RootFailurePropagatesThroughEveryDependent() {
            var a = new FakeStep { execute = (_, _) => Task.FromResult(Failed()) };
            var b = new OtherStep { dependency = a };
            var c = new ThirdStep { dependency = b };
            using var run = new BootHarness(new FakeWindow(), a, b, c);
            run.Start(); run.Tick(); run.Tick(); run.Tick();
            Assert.That(run.Snapshot.Steps.Skip(1).All(x => x.State is BootState.BlockedByDependency), Is.True);
            Assert.That(run.Snapshot.Steps.Select(x => x.RootError).Distinct().Count(), Is.EqualTo(1));
            Assert.That(run.Snapshot.Decision.AffectedSteps.Count, Is.EqualTo(3));
        }

        [Test] public void RetryWaitsForTheOldNativeTaskToSettle() {
            BootContext old = null;
            var gate = new TaskCompletionSource<BootResult>();
            var a = new FakeStep { execute = (ctx, _) => { old = ctx; return gate.Task; } };
            using var run = new BootHarness(new FakeWindow(), a);
            run.Start(); run.Tick(); run.Tick();
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .* Managed/System.InvalidOperationException"));
            old.Begin((TestStage)777); run.Tick();
            Assert.That(run.Answer(run.Snapshot.Decision, BootAction.Retry), Is.True);
            run.Tick();
            Assert.That(a.runs, Is.EqualTo(1));
            a.execute = null; gate.SetResult(BootResult.Succeeded());
            run.Tick(); run.Tick();
            Assert.That(a.runs, Is.EqualTo(2));
            Assert.That(run.Snapshot.Steps[0].Attempt, Is.EqualTo(2));
            old.Progress(.99f); run.Tick();
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
        }

        [Test] public void AnswerCancelsTheWindowAndRejectsDoubleClicks() {
            var window = new CancelWindow();
            var a = new FakeStep { execute = (_, _) => Task.FromResult(Failed()) };
            using var run = new BootHarness(window, a);
            run.Start(); run.Tick(); run.Tick();
            var request = run.Snapshot.Decision;
            Assert.That(run.Answer(request, BootAction.Retry), Is.True);
            Assert.That(window.token.IsCancellationRequested, Is.True);
            Assert.That(run.Answer(request, BootAction.Retry), Is.False);
            a.execute = null;
        }

        [Test] public void WaitForPlayerDoesNotCompleteUntilTheSdkReleasesItsLease() {
            Task<IDisposable> modal = null;
            var pending = new TaskCompletionSource<BootResult>();
            var a = new FakeStep { execute = (ctx, token) => { modal = ctx.WaitForPlayerAsync(token).AsTask(); return pending.Task; } };
            using var run = new BootHarness(new FakeWindow(), a);
            run.Start(); run.Tick(); run.Tick(); run.Tick(60);
            Assert.That(run.Snapshot.Steps[0].State, Is.EqualTo(BootState.WaitingForPlayer));
            Assert.That(run.Completed.IsCompleted, Is.False);
            Assert.That(a.runs, Is.EqualTo(1));
            modal.Result.Dispose(); run.Tick(); pending.SetResult(BootResult.Succeeded()); run.Tick();
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
        }

        [Test] public void FailureActionsMustBeKnownAndUnique() {
            Assert.Throws<ArgumentException>(() => new BootFailure("SDK", "42", "Init", "Error", "Error", new[] { (BootAction)777 }));
            Assert.Throws<ArgumentException>(() => new BootFailure("SDK", "42", "Init", "Error", "Error", new[] { BootAction.Retry, BootAction.Retry }));
        }

        [Test] public void ResumeDoesNotCountTimeWhenNoFramesRanInTheBackground() {
            double time = 0;
            var a = new FakeStep { execute = (_, _) => new TaskCompletionSource<BootResult>().Task };
            using var run = new BootSession(7, new BootPlan(new[] { ("a", (BootStep)a) }), new FakeWindow(), () => new FakeWindow(), () => time);
            run.Start(); run.Tick();
            time = 1; run.Tick();
            run.Paused = true;
            time = 91;
            run.Paused = false;
            time = 92; run.Tick();
            Assert.That(run.Snapshot.ActiveSeconds, Is.EqualTo(2));
            Assert.That(run.Snapshot.Steps[0].ActiveSeconds, Is.EqualTo(2));
        }

        [TestCase(1)] [TestCase(2)] public void EditorSimulationDoesNotCallTheRealStep(int mode) {
            double time = 0;
            var a = new FakeStep();
            var simulations = new System.Collections.Generic.Dictionary<string, (int, double)> { ["a"] = (mode, 10) };
            using var run = new BootSession(8, new BootPlan(new[] { ("a", (BootStep)a) }), new FakeWindow(), () => new FakeWindow(), () => time, simulations);
            if (mode is 1) LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .* EditorSimulation/Injected"));
            run.Start(); run.Tick(); run.Tick();
            if (mode is 1) Assert.That(run.Snapshot.Steps[0].Result.Outcome, Is.EqualTo(BootOutcome.Failed));
            else {
                time = 15; run.Tick();
                Assert.That(run.Snapshot.Steps[0].Slow, Is.True);
                Assert.That(run.Completed.IsCompleted, Is.False);
            }
            Assert.That(a.runs, Is.Zero);
            Assert.That(run.Report.Attempts[0].ExecutionSource, Is.EqualTo("EditorSimulation"));
        }

        private static BootResult Failed() {
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .* Boundary/42"));
            return BootResult.Failed(new("Boundary", "42", "Initialize", "Startup error", "A provider failed.", new[] { BootAction.Retry }));
        }
    }

    internal class CancelWindow : IBootDecisionWindow {
        internal CancellationToken token;
        public UniTask<BootAction> ShowAsync(BootDecisionRequest request, CancellationToken cancellation) {
            token = cancellation;
            return new UniTaskCompletionSource<BootAction>().Task;
        }
    }
}