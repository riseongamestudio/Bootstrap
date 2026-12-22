using Cysharp.Threading.Tasks;
using System;
using System.Linq;
using NUnit.Framework;

namespace RiseOn.Bootstrap.Tests {
    public class BootProfileTests {
        [SetUp] public void Setup() { BootCatalog.RegisterStages(new[] { TestStage.Prepare, TestStage.Finish }, new[] { "Prepare", "Finish" }); }
        [Test] public void WaitingBeforeActivationWaitsForTheBoot() {
            var step = new FakeStep(); var waiter = step.WhenReady();
            Assert.That(waiter.Status, Is.EqualTo(UniTaskStatus.Pending)); Assert.That(step.Result, Is.Null);
        }
        [Test] public void ProfileScheduleOverridesDefaultsAndFreezesItsLists() {
            var step = new FakeStep();
            var profile = BootProfileSettings.Default();
            var schedule = profile.Edit("service", step); schedule.Background = true;
            schedule.Stages[0].Text[0] = "Profile text";
            var plan = new BootPlan(new[] { ("service", (BootStep)step) }, profile);
            schedule.Background = false; schedule.Stages[0].Text.Clear();
            Assert.That(plan.nodes[0].settings.Background, Is.True);
            Assert.That(plan.nodes[0].settings.Stages[0].Text, Is.EqualTo(new[] { "Profile text" }));
            Assert.That(step.CreateDefaults().Background, Is.False);
        }
        [Test] public void ProfileControlsFailurePresentationWithoutReplacingSdkDiagnostics() {
            var failure = new BootFailure("Vendor", "Network", "Prepare", "Vendor title", "Vendor diagnostic", new[] { BootAction.Retry });
            var step = new FakeStep { execute = (_, _) => System.Threading.Tasks.Task.FromResult(BootResult.Failed(failure)) };
            var profile = BootProfileSettings.Default();
            var schedule = profile.Edit("service", step); schedule.FailureTitle = "Localized title"; schedule.FailureMessage = "Localized message";
            using var session = new BootSession(1, new BootPlan(new[] { ("service", (BootStep)step) }, profile), new FakeWindow(), () => null);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error, "Bootstrap service, attempt 1: Vendor/Network\nVendor title: Vendor diagnostic");
            session.Start(); session.Tick(); session.Tick();
            Assert.That(session.Snapshot.Decision.Title, Is.EqualTo("Localized title"));
            Assert.That(session.Snapshot.Decision.Message, Is.EqualTo("Localized message"));
            Assert.That(session.Report.Attempts.Single().Result.Failure, Is.SameAs(failure));
            Assert.That(step.CreateDefaults().FailureTitle, Is.Not.EqualTo("Localized title"));
        }
        [Test] public void DisabledStepReturnsItsOutcomeAndReportKeepsTheReason() {
            var step = new FakeStep(); step.CreateDefaults().Enabled = false;
            using var session = new BootSession(1, new BootPlan(new[] { ("off", (BootStep)step) }), null, () => null);
            Assert.That(step.WhenReady().GetAwaiter().GetResult().Outcome, Is.EqualTo(BootOutcome.Skipped));
            Assert.That(session.Report.Attempts.Single().Result.Reason, Does.Contain("profile"));
        }
        [Test] public void InvalidPlanFaultsCompletionAndStepWaits() {
            var step = new FakeStep(); step.CreateDefaults().Weight = float.NaN;
            using var session = new BootSession(1, new BootPlan(new[] { ("bad", (BootStep)step) }), null, () => null);
            session.Start();
            Assert.That(session.Completed.IsFaulted, Is.True);
            Assert.That(step.Result.Outcome, Is.EqualTo(BootOutcome.Failed));
        }
        [Test] public void MissingProfileStepCannotBeSilentlyIgnored() {
            var profile = BootProfileSettings.Default(); profile.steps.Add(new() { id = "uninstalled", settings = new() });
            Assert.That(new BootPlan(Array.Empty<(string, BootStep)>(), profile).errors.Single(), Does.Contain("uninstalled"));
        }
        [Test] public void SceneResolutionUsesGuidInEditorAndDefaultForUnassignedScenes() {
            var settings = UnityEngine.ScriptableObject.CreateInstance<BootSettings>();
            try {
                var custom = new BootProfileSettings(); settings.profiles.Add(custom);
                settings.scenes.Add(new() { sceneGuid = "test-scene-guid", profile = custom.id });
                Assert.That(settings.ResolveScene(-1, "test-scene-guid").Guid, Is.EqualTo(custom.id));
                Assert.That(settings.ResolveScene(-1, "unassigned"), Is.EqualTo(BootProfileId.Default));
            } finally { UnityEngine.Object.DestroyImmediate(settings); }
        }
        [Test] public void ProfileIdentityRejectsEmptyAndMalformedKeys() {
            Assert.Throws<ArgumentException>(() => new BootProfileId("Gameplay"));
            Assert.That(new BootProfileId(BootProfileId.Default.Guid), Is.EqualTo(BootProfileId.Default));
        }
    }
}