using System;
using System.Linq;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using RiseOn.Core.Editor;
using UnityEditor;

namespace RiseOn.Bootstrap.Editor.Tests {
    public sealed class AiSetupDiagnosticsTests {
        private static SettingsIssue Issue(BuildTarget target = BuildTarget.NoTarget) =>
            new SettingsIssue(target, true, "private-profile private-key exception path")
                .WithIdentity("sample.invalid", "configuration", "Review setup.");
        [Test] public void EmptyValidationDoesNotInventDiagnostics() {
            var provider = new BootstrapIssueProvider(() => Array.Empty<SettingsIssue>());
            Assert.AreEqual("bootstrap", provider.Id);
            Assert.IsEmpty(provider.Collect(new IssueCollectContext(BuildTarget.NoTarget)));
        }
        [TestCase(true)][TestCase(false)] public void EveryQueryValidatesFreshIncludingRepeatedEmptySuccess(bool empty) {
            int calls = 0;
            var provider = new BootstrapIssueProvider(() => { calls++; return empty ? Array.Empty<SettingsIssue>() : new[] { Issue() }; });
            for (int i = 0; i < 4; i++) provider.Collect(new IssueCollectContext(BuildTarget.Android)).ToArray();
            Assert.AreEqual(4, calls);
        }
        [Test] public void ProjectionAggregatesDuplicatesAndOmitsPrivateDataAndActions() {
            bool called = false;
            var issue = new SettingsIssue(BuildTarget.NoTarget, true, "private-profile private-key exception path", "Fix", () => called = true)
                .WithIdentity("sample.invalid", "configuration", "Review setup.");
            var provider = new BootstrapIssueProvider(() => new[] { issue, issue });
            var descriptor = provider.Collect(new IssueCollectContext(BuildTarget.NoTarget)).Single();
            Assert.AreEqual("bootstrap/sample.invalid/configuration/all", descriptor.id);
            Assert.AreEqual("Review setup.", descriptor.message);
            Assert.AreEqual("configuration", descriptor.subject);
            Assert.AreEqual("all", descriptor.target); Assert.IsTrue(descriptor.blocking);
            Assert.AreEqual(IssueSeverity.Error, descriptor.severity); Assert.AreEqual("build", descriptor.scope);
            Assert.IsNull(descriptor.edit); Assert.IsEmpty(descriptor.fixes); Assert.IsFalse(called);
            Assert.AreEqual("private-profile private-key exception path", issue.Message); Assert.IsNotNull(issue.Fix);
        }
        [Test] public void AllTargetsKeepsActualTargetWithoutBleedingToAnotherTarget() {
            var provider = new BootstrapIssueProvider(() => new[] { Issue(BuildTarget.Android) });
            Assert.AreEqual("Android", provider.Collect(new IssueCollectContext(BuildTarget.NoTarget)).Single().target);
            Assert.IsEmpty(provider.Collect(new IssueCollectContext(BuildTarget.iOS)));
            Assert.AreEqual(1, provider.Collect(new IssueCollectContext(BuildTarget.Android)).Count());
        }
        [Test] public void CallerCannotPoisonLaterDescriptors() {
            var provider = new BootstrapIssueProvider(() => new[] { Issue() });
            var first = provider.Collect(new IssueCollectContext(BuildTarget.NoTarget)).Single();
            first.message = "poison"; first.edit = new IssueEditLocator("private", "private");
            var second = provider.Collect(new IssueCollectContext(BuildTarget.NoTarget)).Single();
            Assert.AreEqual("Review setup.", second.message); Assert.IsEmpty(second.fixes); Assert.IsNull(second.edit);
        }
        [Test] public void ScanFailureIsSanitizedWithoutFakeIssueAndCanRetry() {
            int calls = 0;
            var provider = new BootstrapIssueProvider(() => { if (calls++ == 0) throw new Exception("private-key profile-data exception path"); return Array.Empty<SettingsIssue>(); });
            var error = Assert.Throws<InvalidOperationException>(() => provider.Collect(new IssueCollectContext(BuildTarget.NoTarget)).ToArray());
            Assert.AreEqual("Bootstrap setup diagnostics are unavailable.", error.Message); Assert.IsNull(error.InnerException);
            Assert.IsEmpty(provider.Collect(new IssueCollectContext(BuildTarget.NoTarget))); Assert.AreEqual(2, calls);
        }
        [Test] public void BootstrapIdentityLeavesExistingUiCallbackAndFieldsIntact() {
            bool called = false; Action fix = () => called = true;
            var issue = new BootValidationIssue { Message = "private-profile exception-data", Field = "Profiles", Profile = "private-id", Fix = fix, FixLabel = "Original label" };
            var same = issue.WithIdentity("profiles.invalid", "Review profile keys.");
            Assert.AreSame(issue, same); Assert.AreSame(fix, issue.Fix); Assert.AreEqual("Original label", issue.FixLabel);
            Assert.AreEqual("Profiles", issue.Field); Assert.AreEqual("private-id", issue.Profile);
            Assert.AreEqual("private-profile exception-data", issue.Message); Assert.IsFalse(called);
            var descriptor = SettingsIssueProjection.Describe("bootstrap", issue.Diagnostic);
            Assert.AreEqual("Review profile keys.", descriptor.message); Assert.IsEmpty(descriptor.fixes); Assert.IsNull(descriptor.edit);
        }

        [Test] public void SameSizeSameTimestampChangesAreReadOnEveryRequest() {
            var path = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "Bootstrap-fresh-input.txt");
            var time = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            System.IO.File.WriteAllText(path, "good"); System.IO.File.SetLastWriteTimeUtc(path, time);
            try {
                var provider = new BootstrapIssueProvider(() => System.IO.File.ReadAllText(path) == "good" ? Array.Empty<SettingsIssue>() : new[] { Issue() });
                Assert.IsEmpty(provider.Collect(new IssueCollectContext(BuildTarget.Android)));
                var length = new System.IO.FileInfo(path).Length;
                System.IO.File.WriteAllText(path, "bad!"); System.IO.File.SetLastWriteTimeUtc(path, time);
                Assert.AreEqual(length, new System.IO.FileInfo(path).Length);
                Assert.AreEqual(time, System.IO.File.GetLastWriteTimeUtc(path));
                Assert.AreEqual(1, provider.Collect(new IssueCollectContext(BuildTarget.Android)).Count());
                Assert.AreEqual("bad!", System.IO.File.ReadAllText(path));
                Assert.AreEqual(time, System.IO.File.GetLastWriteTimeUtc(path));
                System.IO.File.WriteAllText(path, "good"); System.IO.File.SetLastWriteTimeUtc(path, time);
                Assert.IsEmpty(provider.Collect(new IssueCollectContext(BuildTarget.Android)));
            } finally { System.IO.File.Delete(path); }
        }
        private sealed class CallbackOwner { internal void Fix() { throw new Exception("Must never run"); } }
        private static WeakReference callbackOwner;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static SettingsIssue[] CallbackScan() {
            var owner = new CallbackOwner(); callbackOwner = new WeakReference(owner);
            return new[] { new SettingsIssue(BuildTarget.NoTarget, true, "private", "Fix", owner.Fix).WithIdentity("sample.invalid", "configuration", "Review setup.") };
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void CollectCallback(BootstrapIssueProvider provider) { provider.Collect(new IssueCollectContext(BuildTarget.Android)).ToArray(); }
        [Test] public void CallbackOwnerIsNotRetainedAfterCollection() {
            var provider = new BootstrapIssueProvider(CallbackScan);
            CollectCallback(provider);
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            Assert.IsFalse(callbackOwner.IsAlive);
            GC.KeepAlive(provider);
        }

        internal sealed class KnownStep : BootStep {
            internal bool enabled;
            public override BootStepSettings CreateDefaults() => new BootStepSettings { Enabled = enabled };
            public override void Declare(BootDeclaration declaration) { }
            public override UniTask<BootResult> ExecuteAsync(BootContext context, System.Threading.CancellationToken token) => throw new Exception("Must not execute");
        }
        [Test] public void RegisteredSingletonEnabledResolutionNeverInvokesFactoriesOrEditsProfiles() {
            const string id = "offline-known-singleton"; const string other = "offline-unrelated";
            var step = new KnownStep(); var first = BootProfileSettings.Default(); var second = BootProfileSettings.Default();
            var profiles = new[] { first, second };
            BootCatalog.Register(id, () => throw new Exception("Known factory must not run"), true);
            BootCatalog.Register(other, () => throw new Exception("Unrelated factory must not run"), true);
            try {
                Assert.IsFalse(BootSettingsNavigation.IsEnabled(id, step, () => profiles));
                step.enabled = true;
                Assert.IsTrue(BootSettingsNavigation.IsEnabled(id, step, () => profiles));
                first.steps.Add(new BootProfileStep { id = id, settings = new BootStepSettings { Enabled = false } });
                second.steps.Add(new BootProfileStep { id = id, settings = new BootStepSettings { Enabled = false } });
                Assert.IsFalse(BootSettingsNavigation.IsEnabled(id, step, () => profiles));
                second.steps[0].settings.Enabled = true;
                Assert.IsTrue(BootSettingsNavigation.IsEnabled(id, step, () => profiles));
                Assert.IsFalse(BootSettingsNavigation.IsEnabled("offline-missing", step, () => throw new Exception("Missing id must not read settings")));
                Assert.AreEqual(1, first.steps.Count); Assert.AreEqual(1, second.steps.Count);
                Assert.IsFalse(first.steps[0].settings.Enabled); Assert.IsTrue(second.steps[0].settings.Enabled);
            } finally { BootCatalog.editor.Remove(id); BootCatalog.editor.Remove(other); }
        }
    }
}