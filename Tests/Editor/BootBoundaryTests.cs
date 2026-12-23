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

        [Test] public void RetryWaitsForTheOldNativeTaskToSettle() {
            BootContext old = null;
            var gate = new TaskCompletionSource<BootResult>();
            var a = new FakeStep { player = new(), execute = (ctx, _) => { old = ctx; return gate.Task; } };
            using var run = new BootHarness(a);
            run.Start(); run.Tick(); run.Tick();
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Bootstrap .* Managed/System.InvalidOperationException"));
            old.Begin((TestStage)777); run.Tick();
            a.player.Answer(BootBranch.Retry);
            run.Tick();
            Assert.That(a.runs, Is.EqualTo(1));
            a.execute = null; gate.SetResult(BootResult.Succeeded());
            run.Tick(); run.Tick();
            Assert.That(a.runs, Is.EqualTo(2));
            Assert.That(run.Snapshot.Steps[0].Attempt, Is.EqualTo(2));
            old.Progress(.99f); run.Tick();
            Assert.That(run.Completed.IsCompletedSuccessfully, Is.True);
        }

        [Test] public void ResumeDoesNotCountTimeWhenNoFramesRanInTheBackground() {
            double time = 0;
            var a = new FakeStep { execute = (_, _) => new TaskCompletionSource<BootResult>().Task };
            using var run = new BootSession(7, new BootPlan(new[] { ("a", (BootStep)a) }), () => time);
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
            using var run = new BootSession(8, new BootPlan(new[] { ("a", (BootStep)a) }), () => time, simulations);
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
    }
}