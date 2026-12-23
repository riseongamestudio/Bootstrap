using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseOn.Bootstrap.Editor;

namespace RiseOn.Bootstrap.Tests {
    public class BootSettingsAuthoringTests {
        [Test] public void DuplicateDefaultCreatesNewIdentityAndDeepCopiesEveryScheduleList() {
            var source = BootProfileSettings.Default();
            var schedule = new BootStepSettings { Weight = 7, Background = true, SlowSeconds = 23,
                FailureTitle = "Profile title", FailureMessage = "Profile message", WaitingText = "Please wait",
                RetryText = "Again", ContinueText = "Next", SkipText = "Later", TimeLimit = 12, OnFailure = BootFailureMode.Continue };
            schedule.After.Add("dependency");
            schedule.Stages.Add(new BootStageSettings("Prepare", "First", "Second") { Weight = 3 });
            schedule.Actions.Add(BootAction.Skip);
            source.steps.Add(new BootProfileStep { id = "registered-id", settings = schedule });
            var copy = BootSettingsAuthoring.Duplicate(source, new[] { source, new BootProfileSettings { name = "DefaultCopy" } });

            Assert.That(copy.name, Is.EqualTo("DefaultCopy2"));
            Assert.That(Guid.TryParseExact(copy.id, "N", out _), Is.True);
            Assert.That(copy.id, Is.Not.EqualTo(source.id));
            Assert.That(source.id, Is.EqualTo(BootProfileId.DefaultGuid));
            Assert.That(source.name, Is.EqualTo("Default"));
            var edited = copy.steps.Single();
            Assert.That(edited.id, Is.EqualTo("registered-id"));
            Assert.That(edited.settings, Is.Not.SameAs(schedule));
            Assert.That(edited.settings.Weight, Is.EqualTo(7));
            Assert.That(edited.settings.Background, Is.True);
            Assert.That(edited.settings.SlowSeconds, Is.EqualTo(23));
            Assert.That(edited.settings.TimeLimit, Is.EqualTo(12)); Assert.That(edited.settings.OnFailure, Is.EqualTo(BootFailureMode.Continue));
            Assert.That(edited.settings.FailureTitle, Is.EqualTo("Profile title"));
            Assert.That(edited.settings.FailureMessage, Is.EqualTo("Profile message"));
            Assert.That(edited.settings.WaitingText, Is.EqualTo("Please wait"));
            Assert.That(edited.settings.RetryText, Is.EqualTo("Again"));
            Assert.That(edited.settings.ContinueText, Is.EqualTo("Next"));
            Assert.That(edited.settings.SkipText, Is.EqualTo("Later"));
            Assert.That(edited.settings.After, Is.EqualTo(new[] { "dependency" }));
            Assert.That(edited.settings.Actions, Is.EqualTo(new[] { BootAction.Retry, BootAction.Continue, BootAction.Skip }));
            Assert.That(edited.settings.Stages.Single().Weight, Is.EqualTo(3));
            edited.settings.After.Clear(); edited.settings.Actions.Clear();
            edited.settings.Stages[0].Text[0] = "Copy only"; edited.settings.Stages.Add(new BootStageSettings("Finish", "Done"));
            Assert.That(schedule.After, Is.EqualTo(new[] { "dependency" }));
            Assert.That(schedule.Actions, Is.EqualTo(new[] { BootAction.Retry, BootAction.Continue, BootAction.Skip }));
            Assert.That(schedule.Stages.Single().Text, Is.EqualTo(new[] { "First", "Second" }));
        }

        [Test] public void BuiltInProtectionCannotBeBypassedByCallingListActionsDirectly() {
            var source = BootProfileSettings.Default();
            var custom = new BootProfileSettings { name = "Playable" };
            var profiles = new List<BootProfileSettings> { source, custom };
            Assert.Throws<InvalidOperationException>(() => BootSettingsAuthoring.Rename(source, "Changed"));
            Assert.Throws<InvalidOperationException>(() => BootSettingsAuthoring.Remove(profiles, source));
            Assert.That(profiles, Is.EqualTo(new[] { source, custom }));
            Assert.That(source.name, Is.EqualTo("Default"));
            BootSettingsAuthoring.Rename(custom, "Renamed");
            Assert.That(custom.name, Is.EqualTo("Renamed"));
            BootSettingsAuthoring.Remove(profiles, custom);
            Assert.That(profiles.Single(), Is.SameAs(source));
        }

        [Test] public void ReorderRetainsProfileObjectsAndStableIdsInBothDirections() {
            var first = BootProfileSettings.Default();
            var second = new BootProfileSettings { name = "Second" };
            var third = new BootProfileSettings { name = "Third" };
            var profiles = new List<BootProfileSettings> { first, second, third };
            var ids = profiles.Select(profile => profile.id).ToArray();
            BootSettingsAuthoring.Move(profiles, 0, 2);
            Assert.That(profiles, Is.EqualTo(new[] { second, third, first }));
            BootSettingsAuthoring.Move(profiles, 2, 0);
            Assert.That(profiles, Is.EqualTo(new[] { first, second, third }));
            Assert.That(profiles.Select(profile => profile.id), Is.EqualTo(ids));
            BootSettingsAuthoring.Move(profiles, 1, 1);
            Assert.That(profiles, Is.EqualTo(new[] { first, second, third }));
        }

        [Test] public void InvalidMoveFailsBeforeRemovingAnyValue() {
            var values = new List<string> { "First", "Second" };
            Assert.Throws<ArgumentOutOfRangeException>(() => BootSettingsAuthoring.Move(values, -1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => BootSettingsAuthoring.Move(values, 0, 2));
            Assert.That(values, Is.EqualTo(new[] { "First", "Second" }));
        }

        [Test] public void StatusTextMoveUsesFinalListIndexAndPreservesAllTexts() {
            var values = new List<string> { "Preparing", "Loading", "Finishing" };
            BootSettingsAuthoring.Move(values, 0, 2);
            Assert.That(values, Is.EqualTo(new[] { "Loading", "Finishing", "Preparing" }));
            BootSettingsAuthoring.Move(values, 2, 1);
            Assert.That(values, Is.EqualTo(new[] { "Loading", "Preparing", "Finishing" }));
        }

        [Test] public void NewProfileNamesDoNotCollideWithExistingKeys() {
            var profiles = new[] { new BootProfileSettings { name = "NewProfile" }, new BootProfileSettings { name = "NewProfile2" }, new BootProfileSettings { name = "NewProfile4" } };
            Assert.That(BootSettingsAuthoring.NextName(profiles, "NewProfile"), Is.EqualTo("NewProfile3"));
        }
    }
}