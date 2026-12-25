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
        internal BootStep dependency, extends;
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
        public override void Declare(BootDeclaration declaration) { declaration.Stages<TestStage>(); if (dependency != null) declaration.Requires(dependency); if (extends != null) declaration.Extends(extends); if (handoff) declaration.RequiresBlockingSteps(); }
        public override UniTask<BootResult> ExecuteAsync(BootContext context, CancellationToken token) { runs++; context.Begin(TestStage.Prepare); return execute?.Invoke(context, token).AsImmediate() ?? UniTask.FromResult(BootResult.Succeeded()); }
        internal Player player;
        public override UniTask<BootBranch> HandleFailureAsync(BootFailure failure, BootContext context, CancellationToken token) => player?.AskAsync(failure, context, token) ?? base.HandleFailureAsync(failure, context, token);
    }
    internal class OtherStep : FakeStep { }
    internal class ThirdStep : FakeStep { }
    // Stands for the popup a pack shows when its step fails.
    internal class Player {
        internal int asked;
        internal BootFailure failure;
        internal CancellationToken token;
        private UniTaskCompletionSource<BootBranch> reply;
        internal UniTask<BootBranch> AskAsync(BootFailure failure, BootContext context, CancellationToken token) {
            asked++; this.failure = failure; this.token = token; reply = new();
            return Wait(reply, context);
            static async UniTask<BootBranch> Wait(UniTaskCompletionSource<BootBranch> reply, BootContext context) { using (context.WaitForPlayer()) return await reply.Task; }
        }
        internal bool Answer(BootBranch branch) => reply.TrySetResult(branch);
    }

    [PrebuildSetup(typeof(BootTestSetup))]
    public class BootRunnerTests {
        [SetUp] public void Setup() { BootCatalog.RegisterStages(new[] { TestStage.Prepare, TestStage.Finish }, new[] { "Prepare", "Finish" }); }

        [Test] public void PreparedSnapshotExistsBeforeExecution() {
            var step = new FakeStep(); using var run = new BootHarness(step);
            Assert.That(run.Snapshot.State, Is.EqualTo(BootRunState.Prepared)); Assert.That(step.runs, Is.Zero); Assert.That(run.Report.Attempts.Count, Is.EqualTo(1));
        }
        [Test] public void BlockingCompletionDoesNotWaitForBackground() {
            var a = new FakeStep(); var b = new OtherStep { execute = (_, _) => new TaskCompletionSource<BootResult>().Task }; b.CreateDefaults().Background = true;
            using var run = new BootHarness(a, b); run.Start(); run.Tick(); run.Tick();
            Assert.That(run.Completed.IsCompleted, Is.True); Assert.That(run.Snapshot.Steps[1].State, Is.EqualTo(BootState.Running));
        }
        [Test] public void GameplayHandoffWaitsForBlockingButNotBackgroundOrDisabledSteps() {
            var gate = new TaskCompletionSource<BootResult>();
            var required = new FakeStep { execute = (_, _) => gate.Task };
            var handoff = new OtherStep { handoff = true };
            var background = new ThirdStep { execute = (_, _) => new TaskCompletionSource<BootResult>().Task };
            background.CreateDefaults().Background = true;
            var disabled = new DisabledStep(); disabled.CreateDefaults().Enabled = false;
            using var run = new BootHarness(handoff, required, background, disabled);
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
            using var run = new BootHarness(required, handoff);
            run.Start(); run.Tick();
            Assert.That(run.Snapshot.State, Is.EqualTo(BootRunState.Invalid));
            Assert.That(run.Snapshot.Errors.Any(x => x.Contains(background ? "handoff must be blocking" : "Dependency cycle")), Is.True);
            Assert.That(handoff.runs, Is.Zero); Assert.That(required.runs, Is.Zero);
        }
        [TestCase(true, false, 1)] [TestCase(false, false, 0)] [TestCase(true, true, 0)]
        public void DependentsOfAStepNeedItsExtensionsToo(bool enabled, bool background, int required) {
            var save = new FakeStep(); var gate = new TaskCompletionSource<BootResult>();
            var cloud = new OtherStep { extends = save, execute = (_, _) => gate.Task };
            cloud.CreateDefaults().Enabled = enabled; cloud.CreateDefaults().Background = background;
            var game = new ThirdStep { dependency = save };
            using var run = new BootHarness(game, save, cloud);
            run.Start(); for (var i = 0; i < 4; i++) run.Tick();
            Assert.That(game.runs, Is.EqualTo(1 - required), "The game waits for the extension only while it blocks.");
            if (enabled) gate.SetResult(BootResult.Failed(Failure())); for (var i = 0; i < 4; i++) run.Tick();
            Assert.That(run.Snapshot.Steps.Single(x => x.Name == game.Name).State, Is.EqualTo(BootState.Finished));
            Assert.That(game.runs, Is.EqualTo(1 - required), "It is skipped when the extension leaves nothing to go on with.");
        }
        [Test] public void ExtensionsOfOneStepDoNotNeedEachOther() {
            var save = new FakeStep(); var cloud = new OtherStep { extends = save }; var backup = new ThirdStep { extends = save };
            using var run = new BootHarness(cloud, backup, save);
            run.Start(); for (var i = 0; i < 4; i++) run.Tick();
            Assert.That(cloud.runs + backup.runs, Is.EqualTo(2));
        }
        [Test] public void ACycleThroughAnExtensionSaysWhereItCameFrom() {
            var save = new FakeStep(); var auth = new OtherStep { dependency = save }; var cloud = new ThirdStep { dependency = auth, extends = save };
            using var run = new BootHarness(auth, save, cloud);
            run.Start(); run.Tick();
            Assert.That(run.Snapshot.State, Is.EqualTo(BootRunState.Invalid));
            Assert.That(run.Snapshot.Errors.Single(x => x.Contains("Dependency cycle")), Does.Match(@"-> \S+ \(extends \S+, which \S+ requires\)"));
        }
        [Test] public void GameplayHandoffWaitsForTheAnswerToAFailure() {
            var required = new FakeStep { player = new(), execute = (_, _) => Task.FromResult(BootResult.Failed(Failure())) };
            var handoff = new OtherStep { handoff = true };
            using var run = new BootHarness(required, handoff);
            run.Start(); run.Tick(); run.Tick();
            Assert.That(handoff.runs, Is.Zero); Assert.That(run.Completed.IsCompleted, Is.False);
            Assert.That(run.Snapshot.Steps.Single(x => x.Name == handoff.Name).State, Is.EqualTo(BootState.Pending));
            required.player.Answer(BootBranch.Continue); run.Tick(); run.Tick(); Assert.That(handoff.runs, Is.EqualTo(1));
        }
        [Test] public void GameplayHandoffRunsAfterAStepThatIsUnavailableWithoutFailing() {
            var required = new FakeStep { execute = (_, _) => Task.FromResult(BootResult.Skipped("No decision")) };
            var handoff = new OtherStep { handoff = true };
            using var run = new BootHarness(required, handoff);
            run.Start(); run.Tick(); run.Tick(); run.Tick();
            Assert.That(handoff.runs, Is.EqualTo(1)); Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
        }
        internal class DisabledStep : FakeStep { }
        [Test] public void IndependentBranchesInterleaveAndLaneExcludesContention() {
            var gate = new TaskCompletionSource<BootResult>(); var a = new FakeStep { lane = "Heavy", execute = (_, _) => gate.Task }; var b = new OtherStep { lane = "Heavy" }; var c = new ThirdStep();
            using var run = new BootHarness(a, b, c); run.Start(); run.Tick();
            Assert.That(a.runs, Is.EqualTo(1)); Assert.That(b.runs, Is.Zero); Assert.That(c.runs, Is.EqualTo(1));
            gate.SetResult(BootResult.Succeeded()); run.Tick(); run.Tick(); Assert.That(b.runs, Is.EqualTo(1));
        }
        [TestCase(BootOutcome.Skipped, true)] [TestCase(BootOutcome.NotApplicable, true)] [TestCase(BootOutcome.Degraded, true)] [TestCase(BootOutcome.Failed, false)] [TestCase(BootOutcome.Canceled, false)]
        public void OutcomeDoesNotImplyDependencyReadiness(BootOutcome outcome, bool completes) {
            if (outcome is BootOutcome.Canceled) LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .*OperationCanceledException"));
            var a = new FakeStep { player = new(), execute = (_, _) => Task.FromResult(Result(outcome)) }; var b = new OtherStep { dependency = a };
            using var run = new BootHarness(a, b); run.Start(); run.Tick(); run.Tick();
            // A step without the one it needs is skipped, so the game still starts. Only a failure waits for an answer.
            Assert.That(b.runs, Is.Zero); Assert.That(run.Completed.IsCompleted, Is.EqualTo(completes));
            if (completes) Assert.That(b.Result.Outcome, Is.EqualTo(BootOutcome.Skipped));
            static BootResult Result(BootOutcome outcome) { return outcome switch { BootOutcome.Skipped => BootResult.Skipped("NoFill"), BootOutcome.NotApplicable => BootResult.NotApplicable("Platform"), BootOutcome.Degraded => BootResult.Degraded("Default", false), BootOutcome.Canceled => BootResult.Canceled("Canceled"), _ => BootResult.Failed(Failure()) }; }
        }
        [TestCase(true)] [TestCase(false)] public void AStepThatCancelsItselfHasFailed(bool throws) {
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .*OperationCanceledException[\\s\\S]*SDK timeout"));
            var a = new FakeStep { player = new() }; a.execute = (_, _) => a.runs > 1 ? Task.FromResult(BootResult.Succeeded()) : throws ? throw new OperationCanceledException("SDK timeout") : Task.FromResult(BootResult.Canceled("SDK timeout"));
            using var run = new BootHarness(a); run.Start(); run.Tick(); run.Tick();
            Assert.That(a.player.asked, Is.EqualTo(1));
            a.player.Answer(BootBranch.Retry); run.Tick(); run.Tick(); run.Tick();
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
        }
        [Test] public void ExplicitPostconditionOpensDependents() {
            var a = new FakeStep { execute = (_, _) => Task.FromResult(BootResult.Skipped("NotStartedFromLoadingScene", true)) }; var b = new OtherStep { dependency = a };
            using var run = new BootHarness(a, b); run.Start(); run.Tick(); run.Tick(); run.Tick(); Assert.That(run.Completed.IsCompleted, Is.True);
        }
        [TestCase("cycle")] [TestCase("self")] [TestCase("missing")] [TestCase("disabled")] [TestCase("background")] [TestCase("duplicate")] [TestCase("weight")] [TestCase("stage")] [TestCase("text")]
        public void InvalidPlansDoNotExecute(string problem) {
            var a = new FakeStep(); var b = new OtherStep { dependency = a };
            switch (problem) {
                case "cycle": a.dependency = b; break; case "self": a.dependency = a; break; case "missing": a.dependency = new ThirdStep(); break;
                case "disabled": a.CreateDefaults().Enabled = false; break; case "background": a.CreateDefaults().Background = true; break;
                case "weight": a.CreateDefaults().Weight = float.NaN; break; case "stage": a.CreateDefaults().Stages.Clear(); break;
                case "text": a.CreateDefaults().Stages[0].Text.Clear(); break;
            }
            using var run = problem is "duplicate" ? new BootHarness(a, a) : new BootHarness(a, b);
            run.Start(); run.Tick(); Assert.That(run.Snapshot.State, Is.EqualTo(BootRunState.Invalid)); Assert.That(b.runs, Is.Zero); Assert.That(run.Snapshot.Errors.Count, Is.GreaterThan(0));
        }
        [Test] public void RetryStartsANewAttemptAndTheStepIsNotReadyBefore() {
            var a = new FakeStep { player = new(), execute = (_, _) => Task.FromResult(BootResult.Failed(Failure())) }; var b = new OtherStep { dependency = a };
            using var run = new BootHarness(a, b); var ready = a.WhenReady().AsTask(); run.Start(); run.Tick(); run.Tick();
            Assert.That(ready.IsCompleted, Is.False); Assert.That(a.Result, Is.Null); Assert.That(run.Snapshot.Steps[0].Failure.Code, Is.EqualTo("-98765"));
            a.execute = null; a.player.Answer(BootBranch.Retry); run.Tick(); run.Tick(); run.Tick();
            Assert.That(run.Completed.IsCompleted, Is.True); Assert.That(run.Snapshot.Steps[0].Attempt, Is.EqualTo(2)); Assert.That(b.runs, Is.EqualTo(1));
        }
        [Test] public void IndependentFailuresAskAtTheSameTime() {
            var a = new FakeStep { player = new(), execute = (_, _) => Task.FromResult(BootResult.Failed(Failure())) }; var b = new OtherStep { player = new(), execute = (_, _) => Task.FromResult(BootResult.Failed(Failure())) };
            using var run = new BootHarness(a, b); run.Start(); run.Tick(); run.Tick();
            Assert.That(a.player.asked, Is.EqualTo(1)); Assert.That(b.player.asked, Is.EqualTo(1));
            b.player.Answer(BootBranch.Continue); run.Tick(); Assert.That(run.Completed.IsCompleted, Is.False);
            a.player.Answer(BootBranch.Continue); run.Tick(); Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
        }
        [Test] public void SettingsAreFrozenAndOldSnapshotsAreImmutable() {
            var gate = new TaskCompletionSource<BootResult>(); var a = new FakeStep { execute = (_, _) => gate.Task };
            using var run = new BootHarness(a); var old = run.Snapshot; a.CreateDefaults().Background = true; run.Start(); run.Tick();
            Assert.That(run.Snapshot.Steps[0].Background, Is.False); Assert.That(old.State, Is.EqualTo(BootRunState.Prepared)); Assert.That(old.Steps[0].State, Is.EqualTo(BootState.Pending));
        }
        [Test] public void SlowWarningDoesNotRetryOrComplete() {
            var a = new FakeStep { execute = (_, _) => new TaskCompletionSource<BootResult>().Task }; a.CreateDefaults().SlowSeconds = 1;
            using var run = new BootHarness(a); run.Start(); run.Tick(); run.Tick(10); Assert.That(run.Snapshot.Steps[0].Slow, Is.True); Assert.That(run.Completed.IsCompleted, Is.False); Assert.That(a.runs, Is.EqualTo(1));
        }
        [Test] public void PauseExcludesTechnicalAndRotationTime() {
            var a = new FakeStep { execute = (_, _) => new TaskCompletionSource<BootResult>().Task };
            using var run = new BootHarness(a); run.Start(); run.Tick(); var seconds = run.Snapshot.ActiveSeconds; run.Pause(true); run.Tick(90); Assert.That(run.Snapshot.ActiveSeconds, Is.EqualTo(seconds)); run.Pause(false); run.Tick(1); Assert.That(run.Snapshot.ActiveSeconds, Is.EqualTo(seconds + 1));
        }
        [Test] public void CancelingWaiterDoesNotCancelStep() {
            var a = new FakeStep(); using var run = new BootHarness(a); using var cancel = new CancellationTokenSource(); var waiter = a.WhenReady(cancel.Token); cancel.Cancel(); run.Start(); run.Tick(); run.Tick(); Assert.That(run.Completed.IsCompleted, Is.True); Assert.That(waiter.Status, Is.EqualTo(UniTaskStatus.Canceled)); Assert.That(a.Result.Outcome, Is.EqualTo(BootOutcome.Succeeded));
        }
        [Test] public void InvalidFractionRejectsNonfiniteAndOutOfRangeValues() {
            foreach (var value in new[] { float.NaN, float.PositiveInfinity, -1f, 2f }) {
                LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .* Managed/System.ArgumentOutOfRangeException"));
                var a = new FakeStep { execute = (context, _) => { context.Progress(value); return Task.FromResult(BootResult.Succeeded()); } };
                using var run = new BootHarness(a); run.Start(); run.Tick(); Assert.That(run.Snapshot.Steps[0].Result.Outcome, Is.EqualTo(BootOutcome.Failed));
            }
        }
        [Test] public void UnknownDomainAndCodeRemainUnchanged() {
            var a = new FakeStep { execute = (_, _) => Task.FromResult(BootResult.Failed(Failure())) };
            using var run = new BootHarness(a); run.Start(); run.Tick(); run.Tick(); var failure = run.Report.Attempts[0].Result.Failure; Assert.That(failure.Domain, Is.EqualTo("Vendor.Unrecognized")); Assert.That(failure.Code, Is.EqualTo("-98765"));
        }
        [UnityTest] public IEnumerator WorkerProgressIsAppliedOnHarnessTick() {
            var gate = new TaskCompletionSource<BootResult>(); BootContext captured = null;
            var a = new FakeStep { execute = (context, _) => { captured = context; return gate.Task; } };
            using var run = new BootHarness(a); run.Start(); run.Tick(); run.Tick();
            var worker = Task.Run(() => captured.Progress(.5f)); while (!worker.IsCompleted) yield return null;
            Assert.That(run.Snapshot.Steps[0].Fraction, Is.Null); run.Tick(); Assert.That(run.Snapshot.Steps[0].Fraction, Is.EqualTo(.5f));
        }
        private static BootFailure Failure() { LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .* Vendor.Unrecognized/-98765")); return new("Vendor.Unrecognized", "-98765", "Initialize", "Startup error", "A provider failed."); }
    }
}