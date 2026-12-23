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
    [PrebuildSetup(typeof(BootTestSetup))]
    public class BootRecoveryTests {
        [SetUp] public void Setup() { BootCatalog.RegisterStages(new[] { TestStage.Prepare, TestStage.Finish }, new[] { "Prepare", "Finish" }); }

        [Test] public void CompletedSnapshotKeepsItsVersionWhenNothingChanges() {
            using var run = new BootHarness(new FakeStep());
            run.Start(); run.Tick(); run.Tick();
            var snapshot = run.Snapshot;
            run.Tick(10);
            Assert.That(run.Snapshot, Is.SameAs(snapshot));
        }

        [Test] public void StageWeightsAndStepWeightsUseTheFrozenPlan() {
            var gate = new TaskCompletionSource<BootResult>(); BootContext context = null;
            var step = new FakeStep { execute = (value, _) => { context = value; return gate.Task; } };
            step.CreateDefaults().Stages[0].Weight = 3;
            step.CreateDefaults().Stages[1].Weight = 1;
            using var run = new BootHarness(step);
            run.Start(); run.Tick(); context.Progress(.5f); run.Tick();
            Assert.That(run.Snapshot.Target, Is.EqualTo(.375f));
            Assert.That(run.Snapshot.Indeterminate, Is.True);
            context.Begin(TestStage.Finish); context.Progress(.5f); run.Tick();
            Assert.That(run.Snapshot.Target, Is.EqualTo(.875f));
            Assert.That(run.Snapshot.Indeterminate, Is.False);
        }

        [Test] public void LargeFiniteStageWeightsDoNotOverflowProgress() {
            BootContext context = null;
            var step = new FakeStep { execute = (value, _) => { context = value; return new TaskCompletionSource<BootResult>().Task; } };
            foreach (var stage in step.CreateDefaults().Stages) stage.Weight = float.MaxValue;
            step.CreateDefaults().Weight = float.MaxValue;
            using var run = new BootHarness(step);
            run.Start(); run.Tick();
            context.Begin(TestStage.Finish); context.Progress(.5f); run.Tick();
            Assert.That(run.Snapshot.Target, Is.EqualTo(.75f));
        }

        [Test] public void RetryAfterCompletionOnlyRestartsBackgroundBranch() {
            var blocker = new FakeStep(); var background = new OtherStep { player = new(), execute = (_, _) => Task.FromResult(BootResult.Failed(Failure())) };
            background.CreateDefaults().Background = true;
            var dependent = new ThirdStep { dependency = background }; dependent.CreateDefaults().Background = true;
            using var run = new BootHarness(blocker, background, dependent);
            run.Start(); run.Tick(); run.Tick();
            var completed = run.Completed;
            Assert.That(completed.IsCompletedSuccessfully, Is.True);
            background.execute = null; background.player.Answer(BootBranch.Retry);
            run.Tick(); run.Tick(); run.Tick();
            Assert.That(run.Completed, Is.SameAs(completed));
            Assert.That(blocker.runs, Is.EqualTo(1));
            Assert.That(background.runs, Is.EqualTo(2));
            Assert.That(dependent.runs, Is.EqualTo(1));
        }

        [Test] public void WaitingForThePlayerPausesTheStepsTime() {
            IDisposable lease = null;
            var gate = new TaskCompletionSource<BootResult>();
            var step = new FakeStep { execute = (ctx, _) => { lease = ctx.WaitForPlayer(); return gate.Task; } };
            using var run = new BootHarness(step);
            run.Start(); run.Tick(); run.Tick();
            var before = run.Snapshot.ActiveSeconds; run.Tick(60);
            Assert.That(run.Snapshot.ActiveSeconds, Is.EqualTo(before));
            Assert.That(run.Snapshot.Steps[0].UserSeconds, Is.GreaterThanOrEqualTo(60));
            lease.Dispose(); run.Tick(); run.Tick(1);
            Assert.That(run.Snapshot.Steps[0].State, Is.EqualTo(BootState.Running));
            gate.SetResult(BootResult.Succeeded()); run.Tick();
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
        }

        [UnityTest] public IEnumerator DisposedSessionCancelsQueuedFrameWaiters() {
            Task frame = null;
            var step = new FakeStep { execute = (ctx, _) => { frame = ctx.NextFrameAsync().AsTask(); return new TaskCompletionSource<BootResult>().Task; } };
            var run = new BootHarness(step);
            run.Start(); run.Tick(); run.Dispose();
            for (var i = 0; i < 30 && !frame.IsCompleted; i++) yield return null;
            Assert.That(frame.Exception?.InnerException, Is.InstanceOf<OperationCanceledException>());
        }

        [Test] public void OldWorkerProgressCannotChangeRetriedAttempt() {
            BootContext old = null;
            var step = new FakeStep { player = new(), execute = (ctx, _) => { old = ctx; return Task.FromResult(BootResult.Failed(Failure())); } };
            using var run = new BootHarness(step);
            run.Start(); run.Tick(); run.Tick(); step.player.Answer(BootBranch.Retry);
            step.execute = (_, _) => new TaskCompletionSource<BootResult>().Task;
            run.Tick(); old.Progress(.9f); run.Tick();
            Assert.That(run.Snapshot.Steps[0].Attempt, Is.EqualTo(2));
            Assert.That(run.Snapshot.Steps[0].Fraction, Is.Null);
        }

        private static BootFailure Failure() {
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .* Vendor.Unrecognized/-98765"));
            return new("Vendor.Unrecognized", "-98765", "Initialize", "Startup error", "A provider failed.");
        }
    }
}