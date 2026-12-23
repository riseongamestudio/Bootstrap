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
        [Test] public void ProfileOwnsTheOptionsOfTheStepsPack() {
            var step = new FakeStep(); step.settings.Options = new BootFailureOptions { OnFailure = BootFailureAction.AskPlayer };
            var profile = BootProfileSettings.Default(); var schedule = profile.Edit("service", step);
            Assert.That(schedule.Options, Is.Not.SameAs(step.settings.Options));
            ((BootFailureOptions)schedule.Options).Title = "Localized title";
            var plan = new BootPlan(new[] { ("service", (BootStep)step) }, profile);
            var frozen = (BootFailureOptions)plan.nodes[0].settings.Options;
            Assert.That(frozen.Title, Is.EqualTo("Localized title")); Assert.That(frozen.OnFailure, Is.EqualTo(BootFailureAction.AskPlayer));
            Assert.That(((BootFailureOptions)step.settings.Options).Title, Is.Not.EqualTo("Localized title"));
            // A profile saved before the pack had options gets the pack's defaults.
            schedule.Options = null; Assert.That(((BootFailureOptions)profile.Resolve("service", step).Options).OnFailure, Is.EqualTo(BootFailureAction.AskPlayer));
        }
        [Test] public void DisabledStepReturnsItsOutcomeAndReportKeepsTheReason() {
            var step = new FakeStep(); step.CreateDefaults().Enabled = false;
            using var session = new BootSession(1, new BootPlan(new[] { ("off", (BootStep)step) }));
            Assert.That(step.WhenReady().GetAwaiter().GetResult().Outcome, Is.EqualTo(BootOutcome.Skipped));
            Assert.That(session.Report.Attempts.Single().Result.Reason, Does.Contain("profile"));
        }
        [Test] public void InvalidPlanFaultsCompletionAndStepWaits() {
            var step = new FakeStep(); step.CreateDefaults().Weight = float.NaN;
            using var session = new BootSession(1, new BootPlan(new[] { ("bad", (BootStep)step) }));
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