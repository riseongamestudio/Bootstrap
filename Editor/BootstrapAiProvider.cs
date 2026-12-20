using System;
using System.Collections.Generic;
using System.Linq;
using RiseOn.Core.Editor;
using UnityEditor;

namespace RiseOn.Bootstrap.Editor {
    [InitializeOnLoad]
    internal static class BootstrapIssueProviderRegistration {
        static BootstrapIssueProviderRegistration() {
            Revision.RegisterContext("bootstrap.authoring", BootstrapAction.AuthoringState);
            var actions = new List<ICoreAction>();
            ProviderRegistry.Register<EmptyActionInput>(new BootstrapAction(BootstrapAction.Create), actions);
            ProviderRegistry.Register<EmptyActionInput>(new BootstrapAction(BootstrapAction.ApplyProfiles), actions);
            ProviderRegistry.Register(new BootstrapIssueProvider(), actions.ToArray());
        }
    }
    /// <summary>Read-only projection of existing validation; repeated subjects are aggregated by rule.</summary>
    internal sealed class BootstrapIssueProvider : IIssueProvider {
        public string Id => "bootstrap";
        public string DisplayName => "RiseOn Bootstrap";
        private readonly Func<SettingsIssue[]> scan;
        internal BootstrapIssueProvider() : this(() => BootValidator.ConfigurationIssues(fresh: true).Select(issue => issue.Diagnostic).ToArray()) { }
        internal BootstrapIssueProvider(Func<SettingsIssue[]> scan) { this.scan = scan; }
        public IEnumerable<IssueDescriptor> Collect(IssueCollectContext context) {
            try {
                // Validate on every request. Do not retain SettingsIssue callbacks or cache success.
                return SettingsIssueProjection.Merge(scan().Select(issue => SettingsIssueProjection.Describe(Id, issue)))
                    .Where(issue => context.Target == BuildTarget.NoTarget || issue.Concerns(context.Target)).ToArray();
            } catch (Exception) {
                // Core reports provider failures: never let it serialize private exception data.
                throw new InvalidOperationException("Bootstrap setup diagnostics are unavailable.");
            }
        }
    }
}