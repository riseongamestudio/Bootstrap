using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using RiseOn.Bootstrap.Testing;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Bootstrap.Tests {
    internal enum TestStage { Prepare, Finish }
    internal static class TestTasks {
        // Task.AsUniTask answers one player loop later, even for a finished task. These tests drive every tick themselves.
        internal static UniTask<T> AsImmediate<T>(this Task<T> task) {
            var ready = new UniTaskCompletionSource<T>();
            if (task.IsCompleted) Forward(task);
            else _ = task.ContinueWith(Forward, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return ready.Task;

            void Forward(Task<T> done) {
                if (done.IsCanceled) ready.TrySetCanceled();
                else if (done.IsFaulted) ready.TrySetException(done.Exception.InnerException);
                else ready.TrySetResult(done.Result);
            }
        }
    }
    internal class FakeStep : BootStep {
        internal readonly BootStepSettings settings = new();
        internal BootStep dependency;
        internal Func<BootContext, CancellationToken, Task<BootResult>> execute;
        internal string lane;
        internal int runs;
        internal bool handoff;
        public FakeStep() {
            settings.Stages.Add(new("Prepare", "Preparing")); settings.Stages.Add(new("Finish", "Finishing"));
        }
        public override BootStepSettings CreateDefaults() { return settings; }
        public override string Lane => lane;
        public override bool CanRetry => true;
        public override void Declare(BootDeclaration declaration) { declaration.Stages<TestStage>(); if (dependency != null) declaration.Requires(dependency); if (handoff) declaration.RequiresBlockingSteps(); }
        public override UniTask<BootResult> ExecuteAsync(BootContext context, CancellationToken token) { runs++; context.Begin(TestStage.Prepare); return execute?.Invoke(context, token).AsImmediate() ?? UniTask.FromResult(BootResult.Succeeded()); }
        public override UniTask<BootResult> RecoverAsync(BootAction action, BootContext context, CancellationToken token) { return UniTask.FromResult(BootResult.Degraded("Cached", true)); }
    }
    internal class OtherStep : FakeStep { }
    internal class ThirdStep : FakeStep { }
    internal class FakeWindow : IBootDecisionWindow {
        internal int shown;
        internal TaskCompletionSource<BootAction> reply = new();
        public UniTask<BootAction> ShowAsync(BootDecisionRequest request, CancellationToken token) { shown++; return reply.Task.AsImmediate(); }
    }

    [PrebuildSetup(typeof(BootTestSetup))]
    public class BootRunnerTests {
        [SetUp] public void Setup() { BootCatalog.RegisterStages(new[] { TestStage.Prepare, TestStage.Finish }, new[] { "Prepare", "Finish" }); }

        [Test] public void PreparedSnapshotExistsBeforeExecution() {
            var step = new FakeStep(); using var run = new BootHarness(new FakeWindow(), step);
            Assert.That(run.Snapshot.State, Is.EqualTo(BootRunState.Prepared)); Assert.That(step.runs, Is.Zero); Assert.That(run.Report.Attempts.Count, Is.EqualTo(1));
        }
        [Test] public void BlockingCompletionDoesNotWaitForBackground() {
            var a = new FakeStep(); var b = new OtherStep { execute = (_, _) => new TaskCompletionSource<BootResult>().Task }; b.CreateDefaults().Background = true;
            using var run = new BootHarness(new FakeWindow(), a, b); run.Start(); run.Tick(); run.Tick();
            Assert.That(run.Completed.IsCompleted, Is.True); Assert.That(run.Snapshot.Steps[1].State, Is.EqualTo(BootState.Running));
        }
        [Test] public void GameplayHandoffWaitsForBlockingButNotBackgroundOrDisabledSteps() {
            var gate = new TaskCompletionSource<BootResult>();
            var required = new FakeStep { execute = (_, _) => gate.Task };
            var handoff = new OtherStep { handoff = true };
            var background = new ThirdStep { execute = (_, _) => new TaskCompletionSource<BootResult>().Task };
            background.CreateDefaults().Background = true;
            var disabled = new DisabledStep(); disabled.CreateDefaults().Enabled = false;
            using var run = new BootHarness(null, handoff, required, background, disabled);
            run.Start(); run.Tick(); run.Tick();
            Assert.That(required.runs, Is.EqualTo(1)); Assert.That(background.runs, Is.EqualTo(1));
            Assert.That(disabled.runs, Is.Zero); Assert.That(handoff.runs, Is.Zero);
            gate.SetResult(BootResult.Succeeded()); run.Tick(); run.Tick(); run.Tick();
            Assert.That(handoff.runs, Is.EqualTo(1)); Assert.That(run.Completed.IsCompleted, Is.True);
        }
        [TestCase(false)] [TestCase(true)]
        public void GameplayHandoffRejectsCycleAndBackgroundConfiguration(bool background) {
            var handoff = new OtherStep { handoff = true };
            var required = new FakeStep();
            if (background) handoff.CreateDefaults().Background = true;
            else required.dependency = handoff;
            using var run = new BootHarness(null, required, handoff);
            run.Start(); run.Tick();
            Assert.That(run.Snapshot.State, Is.EqualTo(BootRunState.Invalid));
            Assert.That(run.Snapshot.Errors.Any(x => x.Contains(background ? "handoff must be blocking" : "Dependency cycle")), Is.True);
            Assert.That(handoff.runs, Is.Zero); Assert.That(required.runs, Is.Zero);
        }
        [Test] public void GameplayHandoffWaitsForTheAnswerToAFailure() {
            var required = new FakeStep { execute = (_, _) => Task.FromResult(BootResult.Failed(Failure())) };
            var handoff = new OtherStep { handoff = true };
            using var run = new BootHarness(new FakeWindow(), required, handoff);
            run.Start(); run.Tick(); run.Tick();
            Assert.That(handoff.runs, Is.Zero); Assert.That(run.Completed.IsCompleted, Is.False);
            Assert.That(run.Snapshot.Steps.Single(x => x.Name == handoff.Name).State, Is.EqualTo(BootState.BlockedByDependency));
        }
        [Test] public void GameplayHandoffRunsAfterAStepThatIsUnavailableWithoutFailing() {
            var required = new FakeStep { execute = (_, _) => Task.FromResult(BootResult.Skipped("No decision")) };
            var handoff = new OtherStep { handoff = true };
            using var run = new BootHarness(new FakeWindow(), required, handoff);
            run.Start(); run.Tick(); run.Tick(); run.Tick();
            Assert.That(handoff.runs, Is.EqualTo(1)); Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
        }
        internal class DisabledStep : FakeStep { }
        [Test] public void IndependentBranchesInterleaveAndLaneExcludesContention() {
            var gate = new TaskCompletionSource<BootResult>(); var a = new FakeStep { lane = "Heavy", execute = (_, _) => gate.Task }; var b = new OtherStep { lane = "Heavy" }; var c = new ThirdStep();
            using var run = new BootHarness(new FakeWindow(), a, b, c); run.Start(); run.Tick();
            Assert.That(a.runs, Is.EqualTo(1)); Assert.That(b.runs, Is.Zero); Assert.That(c.runs, Is.EqualTo(1));
            gate.SetResult(BootResult.Succeeded()); run.Tick(); run.Tick(); Assert.That(b.runs, Is.EqualTo(1));
        }
        [TestCase(BootOutcome.Skipped, true)] [TestCase(BootOutcome.NotApplicable, true)] [TestCase(BootOutcome.Degraded, true)] [TestCase(BootOutcome.Failed, false)] [TestCase(BootOutcome.Canceled, false)]
        public void OutcomeDoesNotImplyDependencyReadiness(BootOutcome outcome, bool completes) {
            if (outcome is BootOutcome.Canceled) LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .*OperationCanceledException"));
            var a = new FakeStep { execute = (_, _) => Task.FromResult(Result(outcome)) }; var b = new OtherStep { dependency = a };
            using var run = new BootHarness(new FakeWindow(), a, b); run.Start(); run.Tick(); run.Tick();
            // A step without the one it needs is skipped, so the game still starts. Only a failure waits for an answer.
            Assert.That(b.runs, Is.Zero); Assert.That(run.Completed.IsCompleted, Is.EqualTo(completes));
            if (completes) Assert.That(b.Result.Outcome, Is.EqualTo(BootOutcome.Skipped));
            static BootResult Result(BootOutcome outcome) { return outcome switch { BootOutcome.Skipped => BootResult.Skipped("NoFill"), BootOutcome.NotApplicable => BootResult.NotApplicable("Platform"), BootOutcome.Degraded => BootResult.Degraded("Default", false), BootOutcome.Canceled => BootResult.Canceled("Canceled"), _ => BootResult.Failed(Failure()) }; }
        }
        [TestCase(true)] [TestCase(false)] public void AStepThatCancelsItselfOffersRetry(bool throws) {
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .*OperationCanceledException[\\s\\S]*SDK timeout"));
            var a = new FakeStep(); a.execute = (_, _) => a.runs > 1 ? Task.FromResult(BootResult.Succeeded()) : throws ? throw new OperationCanceledException("SDK timeout") : Task.FromResult(BootResult.Canceled("SDK timeout"));
            var window = new FakeWindow(); using var run = new BootHarness(window, a); run.Start(); run.Tick(); run.Tick();
            Assert.That(window.shown, Is.EqualTo(1)); Assert.That(run.Snapshot.Decision.Choices.Select(x => x.Action), Does.Contain(BootAction.Retry));
            Assert.That(run.Answer(run.Snapshot.Decision, BootAction.Retry), Is.True); run.Tick(); run.Tick(); run.Tick();
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
        }
        [Test] public void ExplicitPostconditionOpensDependents() {
            var a = new FakeStep { execute = (_, _) => Task.FromResult(BootResult.Skipped("NotStartedFromLoadingScene", true)) }; var b = new OtherStep { dependency = a };
            using var run = new BootHarness(new FakeWindow(), a, b); run.Start(); run.Tick(); run.Tick(); run.Tick(); Assert.That(run.Completed.IsCompleted, Is.True);
        }
        [TestCase("cycle")] [TestCase("self")] [TestCase("missing")] [TestCase("disabled")] [TestCase("background")] [TestCase("duplicate")] [TestCase("weight")] [TestCase("stage")] [TestCase("text")] [TestCase("action")]
        public void InvalidPlansDoNotExecute(string problem) {
            var a = new FakeStep(); var b = new OtherStep { dependency = a };
            switch (problem) {
                case "cycle": a.dependency = b; break; case "self": a.dependency = a; break; case "missing": a.dependency = new ThirdStep(); break;
                case "disabled": a.CreateDefaults().Enabled = false; break; case "background": a.CreateDefaults().Background = true; break;
                case "weight": a.CreateDefaults().Weight = float.NaN; break; case "stage": a.CreateDefaults().Stages.Clear(); break;
                case "text": a.CreateDefaults().Stages[0].Text.Clear(); break; case "action": a.CreateDefaults().Actions.Add((BootAction)999); break;
            }
            using var run = problem is "duplicate" ? new BootHarness(new FakeWindow(), a, a) : new BootHarness(new FakeWindow(), a, b);
            run.Start(); run.Tick(); Assert.That(run.Snapshot.State, Is.EqualTo(BootRunState.Invalid)); Assert.That(b.runs, Is.Zero); Assert.That(run.Snapshot.Errors.Count, Is.GreaterThan(0));
        }
        [UnityTest] public IEnumerator RetryReplacesAttemptTasksAndRejectsOldAnswer() {
            var a = new FakeStep { execute = (_, _) => Task.FromResult(BootResult.Failed(Failure())) }; var b = new OtherStep { dependency = a };
            using var run = new BootHarness(new FakeWindow(), a, b); var first = a.WhenReady().AsTask(); run.Start(); run.Tick(); run.Tick();
            var request = run.Snapshot.Decision; while (!first.IsCompleted) yield return null; // Its continuation needs the main thread.
            Assert.That(first.Result.Outcome, Is.EqualTo(BootOutcome.Failed)); Assert.That(run.Answer(request, BootAction.Retry), Is.True);
            a.execute = null; run.Tick(); Assert.That(a.Result, Is.Null); Assert.That(run.Answer(request, BootAction.Retry), Is.False);
            run.Tick(); run.Tick(); Assert.That(run.Completed.IsCompleted, Is.True); Assert.That(run.Snapshot.Steps.All(x => x.Attempt is 2), Is.True);
        }
        [Test] public void IndependentErrorsHaveSerializedDecisionRequests() {
            var a = new FakeStep { execute = (_, _) => Task.FromResult(BootResult.Failed(Failure())) }; var b = new OtherStep { execute = (_, _) => Task.FromResult(BootResult.Failed(Failure())) }; var window = new FakeWindow();
            using var run = new BootHarness(window, a, b); run.Start(); run.Tick(); run.Tick(); Assert.That(window.shown, Is.EqualTo(1));
            Assert.That(run.Answer(run.Snapshot.Decision, BootAction.Continue), Is.True); run.Tick(); run.Tick(); Assert.That(window.shown, Is.EqualTo(2));
        }
        [Test] public void FailureWithoutAllowedActionsOffersRetry() {
            var failure = BootResult.Failed(Failure());
            var a = new FakeStep { execute = (_, _) => Task.FromResult(failure) }; a.CreateDefaults().Actions.Clear();
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("no recovery action of its profile fits"));
            using var run = new BootHarness(new FakeWindow(), a); run.Start(); run.Tick(); run.Tick(); Assert.That(run.Snapshot.Decision.Choices.Select(x => x.Action), Is.EqualTo(new[] { BootAction.Retry })); Assert.That(run.Completed.IsCompleted, Is.False);
        }
        [Test] public void SettingsAreFrozenAndOldSnapshotsAreImmutable() {
            var gate = new TaskCompletionSource<BootResult>(); var a = new FakeStep { execute = (_, _) => gate.Task };
            using var run = new BootHarness(new FakeWindow(), a); var old = run.Snapshot; a.CreateDefaults().Background = true; run.Start(); run.Tick();
            Assert.That(run.Snapshot.Steps[0].Background, Is.False); Assert.That(old.State, Is.EqualTo(BootRunState.Prepared)); Assert.That(old.Steps[0].State, Is.EqualTo(BootState.Pending));
        }
        [Test] public void SlowWarningDoesNotRetryOrComplete() {
            var a = new FakeStep { execute = (_, _) => new TaskCompletionSource<BootResult>().Task }; a.CreateDefaults().SlowSeconds = 1;
            using var run = new BootHarness(new FakeWindow(), a); run.Start(); run.Tick(); run.Tick(10); Assert.That(run.Snapshot.Steps[0].Slow, Is.True); Assert.That(run.Completed.IsCompleted, Is.False); Assert.That(a.runs, Is.EqualTo(1));
        }
        [Test] public void PauseExcludesTechnicalAndRotationTime() {
            var a = new FakeStep { execute = (_, _) => new TaskCompletionSource<BootResult>().Task };
            using var run = new BootHarness(new FakeWindow(), a); run.Start(); run.Tick(); var seconds = run.Snapshot.ActiveSeconds; run.Pause(true); run.Tick(90); Assert.That(run.Snapshot.ActiveSeconds, Is.EqualTo(seconds)); run.Pause(false); run.Tick(1); Assert.That(run.Snapshot.ActiveSeconds, Is.EqualTo(seconds + 1));
        }
        [Test] public void CancelingWaiterDoesNotCancelStep() {
            var a = new FakeStep(); using var run = new BootHarness(new FakeWindow(), a); using var cancel = new CancellationTokenSource(); var waiter = a.WhenReady(cancel.Token); cancel.Cancel(); run.Start(); run.Tick(); run.Tick(); Assert.That(run.Completed.IsCompleted, Is.True); Assert.That(waiter.Status, Is.EqualTo(UniTaskStatus.Canceled)); Assert.That(a.Result.Outcome, Is.EqualTo(BootOutcome.Succeeded));
        }
        [Test] public void InvalidFractionRejectsNonfiniteAndOutOfRangeValues() {
            foreach (var value in new[] { float.NaN, float.PositiveInfinity, -1f, 2f }) {
                LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .* Managed/System.ArgumentOutOfRangeException"));
                var a = new FakeStep { execute = (context, _) => { context.Progress(value); return Task.FromResult(BootResult.Succeeded()); } };
                using var run = new BootHarness(new FakeWindow(), a); run.Start(); run.Tick(); Assert.That(run.Snapshot.Steps[0].Result.Outcome, Is.EqualTo(BootOutcome.Failed));
            }
        }
        [Test] public void UnknownDomainAndCodeRemainUnchanged() {
            var a = new FakeStep { execute = (_, _) => Task.FromResult(BootResult.Failed(Failure())) };
            using var run = new BootHarness(new FakeWindow(), a); run.Start(); run.Tick(); run.Tick(); var failure = run.Report.Attempts[0].Result.Failure; Assert.That(failure.Domain, Is.EqualTo("Vendor.Unrecognized")); Assert.That(failure.Code, Is.EqualTo("-98765"));
        }
        [UnityTest] public IEnumerator WorkerProgressIsAppliedOnHarnessTick() {
            var gate = new TaskCompletionSource<BootResult>(); BootContext captured = null;
            var a = new FakeStep { execute = (context, _) => { captured = context; return gate.Task; } };
            using var run = new BootHarness(new FakeWindow(), a); run.Start(); run.Tick(); run.Tick();
            var worker = Task.Run(() => captured.Progress(.5f)); while (!worker.IsCompleted) yield return null;
            Assert.That(run.Snapshot.Steps[0].Fraction, Is.Null); run.Tick(); Assert.That(run.Snapshot.Steps[0].Fraction, Is.EqualTo(.5f));
        }
        private static BootFailure Failure() { LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .* Vendor.Unrecognized/-98765")); return new("Vendor.Unrecognized", "-98765", "Initialize", "Startup error", "A provider failed.", new[] { BootAction.Retry, BootAction.Continue }); }
    }
}