using System;
using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using RiseOn.Bootstrap.Testing;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Bootstrap.Tests {
    [PrebuildSetup(typeof(BootTestSetup))]
    public class BootFailurePolicyTests {
        // A step whose pack offers Retry only, and one that cannot even retry.
        internal class RetryOnly : FakeStep {
            internal bool retry = true;
            public override bool CanRetry => retry;
            public override UniTask<BootResult> RecoverAsync(BootAction action, BootContext context, System.Threading.CancellationToken token) => throw new InvalidOperationException("Retry only.");
        }
        internal sealed class Late : FakeStep {
            internal BootStep first;
            public override void Declare(BootDeclaration declaration) { base.Declare(declaration); declaration.After(first); }
        }
        internal sealed class Gameplay : FakeStep { internal Gameplay() { handoff = true; } }

        [SetUp] public void Setup() { BootCatalog.RegisterStages(new[] { TestStage.Prepare, TestStage.Finish }, new[] { "Prepare", "Finish" }); }

        [Test] public void ContinueWorksForAPackThatOffersRetryOnly() {
            var failing = Failing(); var dependent = new OtherStep { dependency = failing }; var game = new Gameplay();
            using var run = new BootHarness(new FakeWindow(), failing, dependent, game);
            run.Start(); Tick(run);
            Assert.That(run.Snapshot.Decision.Choices.Select(x => x.Action), Is.EqualTo(new[] { BootAction.Retry, BootAction.Continue }));
            Assert.That(run.Snapshot.Decision.Failure.Code, Is.EqualTo("Offline"));
            Assert.That(run.Answer(run.Snapshot.Decision, BootAction.Continue), Is.True); Tick(run);
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
            Assert.That(failing.Result.Outcome, Is.EqualTo(BootOutcome.Failed)); Assert.That(failing.Result.Failure.Code, Is.EqualTo("Offline"));
            Assert.That(dependent.runs, Is.Zero); Assert.That(dependent.Result.Outcome, Is.EqualTo(BootOutcome.Skipped)); Assert.That(dependent.Result.Reason, Does.Contain("Offline"));
            Assert.That(game.runs, Is.EqualTo(1)); Assert.That(run.Snapshot.Target, Is.EqualTo(1));
        }
        [Test] public void ContinueModeNeverAsks() {
            var failing = Failing(); failing.settings.OnFailure = BootFailureMode.Continue; var window = new FakeWindow();
            using var run = new BootHarness(window, failing, new Gameplay()); run.Start(); Tick(run);
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True); Assert.That(window.shown, Is.Zero); Assert.That(failing.Result.Outcome, Is.EqualTo(BootOutcome.Failed));
        }
        [Test] public void ContinueModeUsesThePacksOwnWayToGoOn() {
            var step = new FakeStep { execute = (_, _) => Task.FromResult(Failure(BootAction.Retry, BootAction.Continue)) }; step.settings.OnFailure = BootFailureMode.Continue;
            var dependent = new OtherStep { dependency = step }; var window = new FakeWindow();
            using var run = new BootHarness(window, step, dependent); run.Start(); Tick(run);
            Assert.That(step.Result.Outcome, Is.EqualTo(BootOutcome.Degraded)); Assert.That(dependent.runs, Is.EqualTo(1)); Assert.That(window.shown, Is.Zero);
        }
        [TestCase(BootFailureMode.Automatic, 0)] [TestCase(BootFailureMode.AskPlayer, 1)]
        public void BackgroundStepAsksOnlyWhenTheGameWantsIt(BootFailureMode mode, int shown) {
            var failing = Failing(); failing.settings.Background = true; failing.settings.OnFailure = mode; var window = new FakeWindow();
            using var run = new BootHarness(window, failing, new OtherStep()); run.Start(); Tick(run);
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True); Assert.That(window.shown, Is.EqualTo(shown));
        }
        [Test] public void AStepThatCannotRetryStillLetsThePlayerIn() {
            var failing = Failing(); failing.retry = false; failing.settings.Actions.Clear();
            LogAssert.Expect(LogType.Error, new Regex("no recovery action of its profile fits"));
            using var run = new BootHarness(new FakeWindow(), failing); run.Start(); Tick(run);
            Assert.That(run.Answer(run.Snapshot.Decision, BootAction.Continue), Is.True); Tick(run); Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
        }
        [Test] public void AMissingPostconditionSkipsDependentsInsteadOfBlockingThem() {
            var first = new FakeStep { execute = (_, _) => Task.FromResult(BootResult.Skipped("Not here")) }; var second = new OtherStep { dependency = first }; var third = new ThirdStep { dependency = second };
            using var run = new BootHarness(new FakeWindow(), first, second, third); run.Start(); Tick(run);
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True); Assert.That(second.runs + third.runs, Is.Zero); Assert.That(third.Result.Outcome, Is.EqualTo(BootOutcome.Skipped));
        }
        [Test] public void AfterOnlyOrdersTheSteps() {
            var failing = Failing(); failing.settings.OnFailure = BootFailureMode.Continue; var late = new Late { first = failing };
            using var run = new BootHarness(new FakeWindow(), late, failing); run.Start(); run.Tick(); Assert.That(late.runs, Is.Zero); Tick(run);
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True); Assert.That(late.runs, Is.EqualTo(1)); Assert.That(late.Result.Outcome, Is.EqualTo(BootOutcome.Succeeded));
        }
        [TestCase(true)] [TestCase(false)] public void AfterIgnoresADisabledOrBackgroundStep(bool disabled) {
            var first = new FakeStep(); first.settings.Enabled = !disabled; first.settings.Background = !disabled; var late = new Late { first = first };
            using var run = new BootHarness(new FakeWindow(), late, first); run.Start(); Tick(run); Assert.That(run.Completed.IsCompletedSuccessfully, Is.True); Assert.That(late.runs, Is.EqualTo(1));
        }
        [Test] public void TimeLimitFailsAHangingStepAndRetryRunsIt() {
            var step = new RetryOnly { execute = (_, _) => new TaskCompletionSource<BootResult>().Task }; step.settings.TimeLimit = 5;
            LogAssert.Expect(LogType.Error, new Regex("Bootstrap/TimeLimit"));
            using var run = new BootHarness(new FakeWindow(), step); run.Start(); run.Tick(); run.Tick(4); Assert.That(run.Snapshot.Decision, Is.Null);
            run.Pause(true); run.Tick(90); run.Pause(false); Assert.That(run.Snapshot.Decision, Is.Null);
            run.Tick(2); Tick(run); Assert.That(run.Snapshot.Decision.Failure.Code, Is.EqualTo("TimeLimit"));
            step.execute = null; Assert.That(run.Answer(run.Snapshot.Decision, BootAction.Retry), Is.True); Tick(run);
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True); Assert.That(step.runs, Is.EqualTo(2));
        }
        [UnityTest] public IEnumerator RetryAfterBootRunsTheStepAndWhatItSkippedOnly() {
            var failing = Failing(); failing.settings.OnFailure = BootFailureMode.Continue; var dependent = new OtherStep { dependency = failing }; var game = new Gameplay();
            using var run = new BootHarness(new FakeWindow(), failing, dependent, game); run.Start(); Tick(run); Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
            failing.execute = null; run.Retry(dependent);
            var wait = dependent.WhenReady().AsTask(); Assert.That(wait.IsCompleted, Is.False); Tick(run);
            while (!wait.IsCompleted) yield return null;
            Assert.That(wait.Result.Outcome, Is.EqualTo(BootOutcome.Succeeded)); Assert.That(failing.runs, Is.EqualTo(2)); Assert.That(dependent.runs, Is.EqualTo(1)); Assert.That(game.runs, Is.EqualTo(1));
            Assert.That(run.Snapshot.Target, Is.EqualTo(1)); run.Retry(failing); Tick(run); Assert.That(failing.runs, Is.EqualTo(2));
        }
        [Test] public void RetryAnswersTheOpenDecisionAndRejectsAFinalFailure() {
            var failing = Failing(); using var run = new BootHarness(new FakeWindow(), failing); run.Start(); Tick(run); Assert.That(run.Snapshot.Decision, Is.Not.Null);
            failing.execute = null; run.Retry(failing); Tick(run); Assert.That(run.Snapshot.Decision, Is.Null); Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
            var final = Failing(); final.retry = false; final.settings.OnFailure = BootFailureMode.Continue;
            using var other = new BootHarness(new FakeWindow(), final); other.Start(); Tick(other); Assert.Throws<InvalidOperationException>(() => other.Retry(final));
        }
        private static void Tick(BootHarness run) { for (var i = 0; i < 6; i++) run.Tick(); }
        private static RetryOnly Failing() { var failure = Failure(BootAction.Retry); return new() { execute = (_, _) => Task.FromResult(failure) }; }
        private static BootResult Failure(params BootAction[] actions) {
            LogAssert.Expect(LogType.Error, new Regex("Store/Offline"));
            return BootResult.Failed(new("Store", "Offline", "Connect", "No store", "The store did not answer.", actions));
        }
    }
}