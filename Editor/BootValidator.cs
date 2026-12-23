using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using RiseOn.Core.Editor;

namespace RiseOn.Bootstrap.Editor {
    internal enum BootIssueTarget { Settings, BuildProfile, Asset }
    internal sealed class BootValidationIssue {
        internal string Message, Step, Field, Asset, Profile, FixLabel;
        internal Action Fix;
        internal SettingsIssue Diagnostic { get; private set; }
        internal BootValidationIssue WithIdentity(string rule, string safeMessage) {
            Diagnostic = new SettingsIssue(BuildTarget.NoTarget, true, Message).WithIdentity(rule, "configuration", safeMessage);
            return this;
        }
        internal BootIssueTarget Target;
        internal string Button => Fix != null ? FixLabel ?? "Apply profile keys" : Target switch { BootIssueTarget.BuildProfile => "Open Build Profiles", BootIssueTarget.Asset => "Select asset", _ => "Edit " + ObjectNames.NicifyVariableName(Field ?? "Startup") };
    }
    internal sealed class BootValidator : IPreprocessBuildWithReport {
        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report) {
            if (BootstrapSdk.testMarker?.Invoke() is true) return;
            var errors = Errors().ToArray();
            if (errors.Length > 0) throw new BuildFailedException("Bootstrap:\n" + string.Join("\n", errors));
        }
        internal static IEnumerable<string> Errors() {
            return BootSettings.Current.profiles.SelectMany(profile => BootPlan.Catalog(profile).errors.Select(error => profile.name + ": " + error)).Concat(ConfigurationErrors());
        }
        internal static IEnumerable<string> ConfigurationErrors() { return ConfigurationIssues().Select(x => x.Message); }
        internal static IEnumerable<BootValidationIssue> ConfigurationIssues(bool fresh = false) {
            var settings = BootSettings.Current;
            string profileProblem = null;
            try { BootProfilesFile.Current(); } catch (Exception error) { profileProblem = error.Message; }
            if (profileProblem != null) yield return new BootValidationIssue { Message = profileProblem, Field = "Profiles" }.WithIdentity("profiles.invalid", "Profile keys are invalid. Review profile identifiers and uniqueness in Bootstrap settings.");
            else if (BootProfilesFile.Pending()) yield return new BootValidationIssue { Message = "Profile keys differ from the applied API. Apply profile keys, or Preview renames and Refactor callers.", Field = "Profiles", Fix = BootProfilesFile.Renames(BootProfilesFile.Current()).Length is 0 ? () => BootProfilesFile.Apply() : null }.WithIdentity("profiles.pending", "Profile keys differ from the applied API. Review and apply profile keys in Bootstrap settings.");
            if (!settings.profiles.Any(x => x.id == BootProfileId.DefaultGuid && x.name is "Default")) yield return new BootValidationIssue { Message = "Keep the built-in Default profile.", Field = "Profiles" }.WithIdentity("profiles.default", "Keep the built-in Default profile.");
            if (!settings.profiles.Any(x => x.id == settings.defaultProfile)) yield return new BootValidationIssue { Message = "Choose an existing profile for unassigned scenes.", Field = "Profiles" }.WithIdentity("profiles.unassigned", "Choose an existing profile for unassigned scenes.");
            foreach (var binding in settings.scenes) {
                if (!settings.profiles.Any(x => x.id == binding.profile)) yield return new BootValidationIssue { Message = "A scene binding references a missing profile.", Field = "SceneProfiles" }.WithIdentity("binding.profile", "A scene binding references a missing profile.");
                var path = AssetDatabase.GUIDToAssetPath(binding.sceneGuid);
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) yield return new BootValidationIssue { Message = "A bound scene is missing. Remove or replace the binding.", Field = "SceneProfiles" }.WithIdentity("binding.scene", "A bound scene is missing. Remove or replace the binding.");
                if (settings.scenes.Count(x => x.sceneGuid == binding.sceneGuid) > 1) yield return new BootValidationIssue { Message = "A scene is bound more than once. Remove the duplicate binding.", Field = "SceneProfiles" }.WithIdentity("binding.duplicate", "A scene is bound more than once. Remove the duplicate binding.");
            }
            if (!SessionState.GetBool("RiseOn.Bootstrap.TestRun", false)) {
                foreach (var marker in (fresh ? AssetDatabase.FindAssets("RiseOnBootstrapperTestRun t:TextAsset").Select(AssetDatabase.GUIDToAssetPath) : AssetFindUtility.Paths("RiseOnBootstrapperTestRun t:TextAsset")))
                    yield return new BootValidationIssue { Message = "A stale test marker exists. Remove it before a normal build.", Target = BootIssueTarget.Asset, Asset = marker }.WithIdentity("test-marker", "A stale Bootstrap test marker exists. Remove it before a normal build.");
            }
            var owners = (fresh ? AssetDatabase.FindAssets("t:BootSettings").Select(AssetDatabase.GUIDToAssetPath) : AssetFindUtility.Paths("t:BootSettings")).Where(x => x.Replace('\\', '/').Contains("/Resources/") && System.IO.Path.GetFileNameWithoutExtension(x) is BootSettings.ResourcePath).ToArray();
            if (owners.Length > 1) foreach (var owner in owners) yield return new BootValidationIssue { Message = "Keep exactly one RiseOnBootstrapperSettings asset in Resources: " + owner, Target = BootIssueTarget.Asset, Asset = owner }.WithIdentity("settings.duplicate", "Keep exactly one Bootstrap settings asset in Resources.");
            if (settings.customDecisionView != null) {
                var view = settings.customDecisionView;
                if (!UnityEditor.PrefabUtility.IsPartOfPrefabAsset(view) || view.transform.parent != null || !view.gameObject.activeSelf || !view.enabled)
                    yield return new BootValidationIssue { Message = "Custom Decision View must be an active prefab root with an enabled BootDecisionView.", Field = nameof(BootSettings.customDecisionView) }.WithIdentity("decision.root", "Custom Decision View must be an active prefab root with an enabled BootDecisionView.");
                if (view.Document == null || view.Document.panelSettings == null && view.Document.visualTreeAsset != null || !view.Document.enabled || view.GetComponentsInChildren<UnityEngine.UIElements.UIDocument>(true).Length != 1)
                    yield return new BootValidationIssue { Message = "Custom Decision View requires one enabled UIDocument with PanelSettings.", Field = nameof(BootSettings.customDecisionView) }.WithIdentity("decision.document", "Custom Decision View requires one enabled UIDocument with PanelSettings.");
                if (view.GetComponentInChildren<Canvas>(true) != null || view.GetComponentInChildren<UnityEngine.EventSystems.EventSystem>(true) != null)
                    yield return new BootValidationIssue { Message = "Custom Decision View must use UI Toolkit and must not contain a Canvas or EventSystem.", Field = nameof(BootSettings.customDecisionView) }.WithIdentity("decision.toolkit", "Custom Decision View must use UI Toolkit without a Canvas or EventSystem.");
            }
            if (settings.decisionSortingOrder < short.MinValue || settings.decisionSortingOrder > short.MaxValue)
                yield return new BootValidationIssue { Message = "Decision sorting order must fit Unity's sorting order range.", Field = nameof(BootSettings.decisionSortingOrder) }.WithIdentity("decision.order", "Decision sorting order must fit Unity sorting order range.");
            if (settings.loadingSortingOrder < short.MinValue || settings.loadingSortingOrder > short.MaxValue)
                yield return new BootValidationIssue { Message = "Loading sorting order must fit Unity's sorting order range.", Field = nameof(BootSettings.loadingSortingOrder) }.WithIdentity("loading.order", "Loading sorting order must fit Unity sorting order range.");
        }
    }
}