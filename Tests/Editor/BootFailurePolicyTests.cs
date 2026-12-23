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
        internal class Once : FakeStep { internal bool retry = true; public override bool CanRetry => retry; }
        [Serializable] internal sealed class Handler : BootFailureHandler {
            [NonSerialized] internal static BootFailure seen;
            public override UniTask<BootBranch> HandleAsync(BootFailure failure, BootContext context, System.Threading.CancellationToken token) { seen = failure; return UniTask.FromResult(BootBranch.ContinueWith(BootResult.Degraded("Local mode", true))); }
        }
        internal sealed class Late : FakeStep {
            internal BootStep first;
            public override void Declare(BootDeclaration declaration) { base.Declare(declaration); declaration.After(first); }
        }
        internal sealed class Gameplay : FakeStep { internal Gameplay() { handoff = true; } }

        [SetUp] public void Setup() { BootCatalog.RegisterStages(new[] { TestStage.Prepare, TestStage.Finish }, new[] { "Prepare", "Finish" }); }

        [Test] public void WithoutOptionsTheGameGoesOnAndDependentsAreSkipped() {
            var failing = Failing(); var dependent = new OtherStep { dependency = failing }; var game = new Gameplay();
            using var run = new BootHarness(failing, dependent, game); run.Start(); Tick(run);
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
            Assert.That(failing.Result.Outcome, Is.EqualTo(BootOutcome.Failed)); Assert.That(failing.Result.Failure.Code, Is.EqualTo("Offline"));
            Assert.That(dependent.runs, Is.Zero); Assert.That(dependent.Result.Outcome, Is.EqualTo(BootOutcome.Skipped)); Assert.That(dependent.Result.Reason, Does.Contain("Offline"));
            Assert.That(game.runs, Is.EqualTo(1)); Assert.That(run.Snapshot.Target, Is.EqualTo(1));
        }
        [Test] public void APackMayGoOnWithItsOwnFallback() {
            var step = Failing(); step.player = new(); var dependent = new OtherStep { dependency = step };
            using var run = new BootHarness(step, dependent); run.Start(); Tick(run);
            step.player.Answer(BootBranch.ContinueWith(BootResult.Degraded("Cached", true))); Tick(run);
            Assert.That(step.Result.Outcome, Is.EqualTo(BootOutcome.Degraded)); Assert.That(dependent.runs, Is.EqualTo(1));
        }
        [Test] public void AHandlerThatThrowsDoesNotHoldTheGame() {
            var step = Failing(); step.settings.Options = new Broken(); LogAssert.Expect(LogType.Error, new Regex("failure handler ended without an answer[\\s\\S]*Broken handler"));
            using var run = new BootHarness(step); run.Start(); Tick(run); Assert.That(run.Completed.IsCompletedSuccessfully, Is.True); Assert.That(step.Result.Outcome, Is.EqualTo(BootOutcome.Failed));
        }
        [Serializable] internal sealed class Broken : BootStepOptions { public override UniTask<BootBranch> HandleFailureAsync(BootFailure failure, BootContext context, System.Threading.CancellationToken token) => throw new InvalidOperationException("Broken handler"); }
        [Test] public void HoldKeepsTheLoadingScreenUntilTheStepRunsAgain() {
            var step = Failing(); step.settings.Options = new BootFailureOptions { OnFailure = BootFailureAction.Hold };
            using var run = new BootHarness(step); run.Start(); Tick(run); run.Tick(600);
            Assert.That(run.Completed.IsCompleted, Is.False); Assert.That(run.Snapshot.Steps[0].State, Is.EqualTo(BootState.HandlingFailure));
            step.execute = null; run.Retry(step); Tick(run); Assert.That(run.Completed.IsCompletedSuccessfully, Is.True); Assert.That(step.runs, Is.EqualTo(2));
        }
        [Test] public void CustomHandlerOfTheGameDecides() {
            var step = Failing(); step.settings.Options = new BootFailureOptions { OnFailure = BootFailureAction.Custom, Custom = new Handler() }; var dependent = new OtherStep { dependency = step };
            using var run = new BootHarness(step, dependent); run.Start(); Tick(run);
            Assert.That(Handler.seen.Code, Is.EqualTo("Offline")); Assert.That(step.Result.Source, Is.EqualTo("Local mode")); Assert.That(dependent.runs, Is.EqualTo(1));
        }
        [Test] public void OptionsReportWhatIsMissing() {
            Assert.That(new BootFailureOptions().Validate(), Is.Empty);
            Assert.That(new BootFailureOptions { OnFailure = BootFailureAction.Custom }.Validate().Count(), Is.EqualTo(1));
            Assert.That(new BootFailureOptions { OnFailure = BootFailureAction.AskPlayer, RetryText = "" }.Validate().Count(), Is.EqualTo(1));
            var step = new FakeStep(); step.settings.Options = new BootFailureOptions { OnFailure = BootFailureAction.Custom };
            var plan = new BootPlan(new[] { ("Fixture", (BootStep)step) });
            Assert.That(plan.issues.Any(x => x.Step is "Fixture" && x.Field is nameof(BootStepSettings.Options)), Is.True);
        }
        [Test] public void AMissingPostconditionSkipsDependentsInsteadOfBlockingThem() {
            var first = new FakeStep { execute = (_, _) => Task.FromResult(BootResult.Skipped("Not here")) }; var second = new OtherStep { dependency = first }; var third = new ThirdStep { dependency = second };
            using var run = new BootHarness(first, second, third); run.Start(); Tick(run);
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True); Assert.That(second.runs + third.runs, Is.Zero); Assert.That(third.Result.Outcome, Is.EqualTo(BootOutcome.Skipped));
        }
        [Test] public void AfterOnlyOrdersTheSteps() {
            var failing = Failing(); var late = new Late { first = failing };
            using var run = new BootHarness(late, failing); run.Start(); run.Tick(); Assert.That(late.runs, Is.Zero); Tick(run);
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True); Assert.That(late.runs, Is.EqualTo(1)); Assert.That(late.Result.Outcome, Is.EqualTo(BootOutcome.Succeeded));
        }
        [TestCase(true)] [TestCase(false)] public void AfterIgnoresADisabledOrBackgroundStep(bool disabled) {
            var first = new FakeStep(); first.settings.Enabled = !disabled; first.settings.Background = !disabled; var late = new Late { first = first };
            using var run = new BootHarness(late, first); run.Start(); Tick(run); Assert.That(run.Completed.IsCompletedSuccessfully, Is.True); Assert.That(late.runs, Is.EqualTo(1));
        }
        [Test] public void TimeLimitFailsAHangingStepAndRetryRunsIt() {
            var step = new Once { player = new(), execute = (_, _) => new TaskCompletionSource<BootResult>().Task }; step.settings.TimeLimit = 5;
            LogAssert.Expect(LogType.Error, new Regex("Bootstrap/TimeLimit"));
            using var run = new BootHarness(step); run.Start(); run.Tick(); run.Tick(4); Assert.That(step.player.asked, Is.Zero);
            run.Pause(true); run.Tick(90); run.Pause(false); Assert.That(step.player.asked, Is.Zero);
            run.Tick(2); Tick(run); Assert.That(step.player.failure.Code, Is.EqualTo("TimeLimit"));
            step.execute = null; step.player.Answer(BootBranch.Retry); Tick(run);
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True); Assert.That(step.runs, Is.EqualTo(2));
        }
        [UnityTest] public IEnumerator RetryAfterBootRunsTheStepAndWhatItSkippedOnly() {
            var failing = Failing(); var dependent = new OtherStep { dependency = failing }; var game = new Gameplay();
            using var run = new BootHarness(failing, dependent, game); run.Start(); Tick(run); Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
            failing.execute = null; run.Retry(dependent);
            var wait = dependent.WhenReady().AsTask(); Assert.That(wait.IsCompleted, Is.False); Tick(run);
            while (!wait.IsCompleted) yield return null;
            Assert.That(wait.Result.Outcome, Is.EqualTo(BootOutcome.Succeeded)); Assert.That(failing.runs, Is.EqualTo(2)); Assert.That(dependent.runs, Is.EqualTo(1)); Assert.That(game.runs, Is.EqualTo(1));
            Assert.That(run.Snapshot.Target, Is.EqualTo(1)); run.Retry(failing); Tick(run); Assert.That(failing.runs, Is.EqualTo(2));
        }
        [Test] public void RetryClosesTheOpenQuestionAndRejectsAFinalFailure() {
            var failing = Failing(); failing.player = new(); using var run = new BootHarness(failing); run.Start(); Tick(run); Assert.That(failing.player.asked, Is.EqualTo(1));
            failing.execute = null; run.Retry(failing); Tick(run); Assert.That(failing.player.token.IsCancellationRequested, Is.True); Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
            var final = Failing(); final.retry = false;
            using var other = new BootHarness(final); other.Start(); Tick(other); Assert.Throws<InvalidOperationException>(() => other.Retry(final));
        }
        private static void Tick(BootHarness run) { for (var i = 0; i < 6; i++) run.Tick(); }
        private static Once Failing() {
            LogAssert.Expect(LogType.Error, new Regex("Store/Offline"));
            var failure = BootResult.Failed(new("Store", "Offline", "Connect", "No store", "The store did not answer."));
            return new() { execute = (_, _) => Task.FromResult(failure) };
        }
    }
}