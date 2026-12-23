using System;
using System.Collections.Generic;
using System.Linq;
using RiseOn.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Bootstrap.Editor {
    public interface IBootStepEditor {
        bool Supports(BootStep step);
        void Draw(BootStep step);
    }

    internal sealed partial class BootSettingsProvider : SettingsProvider {
        private BootPlan plan;
        private string profileId = BootProfileId.DefaultGuid;
        private BootProfilesFile.Preview renamePreview;
        private BootProfileSettings Profile => BootSettings.Current.profiles.FirstOrDefault(x => x.id == profileId) ?? BootSettings.Current.profiles.FirstOrDefault();
        private Vector2 scroll;
        private UnityEngine.UIElements.VisualElement root;
        private string selected;
        private static BootSettingsProvider active;
        private int pickRevision;
        private static string pendingStep;
        private string focus;
        private bool navigate;
        private readonly List<BootValidationIssue> issues = new();
        internal const string Path = "Project/RiseOn/Bootstrap";
        internal BootSettingsProvider() : base(Path, SettingsScope.Project) { label = "Bootstrap"; }
        [SettingsProvider] private static SettingsProvider Create() { return new BootSettingsProvider(); }
        [MenuItem("RiseOn/Bootstrap", priority = 1000)]
        internal static void Open() { SettingsService.OpenProjectSettings(Path); }
        public override void OnActivate(string searchContext, UnityEngine.UIElements.VisualElement rootElement) {
            pickRevision++;
            active = this;
            root = rootElement;
            Undo.undoRedoPerformed += Refresh;
            ObjectChangeEvents.changesPublished += OnChanged;
            EditorApplication.projectChanged += Refresh;
            Refresh();
            if (pendingStep != null) { Select(pendingStep); pendingStep = null; }
        }
        public override void OnDeactivate() {
            pickRevision++;
            try { Leave(EditorUtility.DisplayDialog); }
            catch (Exception error) { Debug.LogError("Bootstrap profile keys remain unapplied: " + error.Message); }
            if (ReferenceEquals(active, this)) active = null;
            Undo.undoRedoPerformed -= Refresh;
            ObjectChangeEvents.changesPublished -= OnChanged;
            EditorApplication.projectChanged -= Refresh;
            root = null;
            stepRows.Clear();
            pickedShaders.Clear();
            shaderDropLit = sceneDropLit = false;
        }
        internal static void Leave(Func<string, string, string, string, bool> confirm) {
            if (!BootProfilesFile.Pending()) return;
            BootProfilesFile.Preview preview;
            try { preview = BootProfilesFile.PreviewRenames(); }
            catch (Exception error) {
                if (confirm("Invalid unapplied profile keys", error.Message + "\nDiscard restores applied names and membership. Removed profiles return with default schedules; added profiles must be unbound. Existing schedules, scene bindings, and scripts stay unchanged.", "Discard key edits", "Keep key edits")) BootProfilesFile.DiscardKeys();
                return;
            }
            var message = "Apply profile additions, removals, names, and these caller edits?\n" + string.Join("\n", preview.Paths) + "\nDiscard restores applied names and membership. Removed profiles return with default schedules; added profiles must be unbound. Existing schedules, scene bindings, and scripts stay unchanged.";
            if (confirm("Unapplied profile keys", message, "Apply keys and callers", "Discard key edits")) BootProfilesFile.Apply(preview);
            else BootProfilesFile.DiscardKeys();
        }
        private void OnChanged(ref ObjectChangeEventStream changes) { Refresh(); }
        private void RequestRepaint() {
            if (Event.current != null) RepaintUtility.Request();
            else if (root != null) {
                root.MarkDirtyRepaint();
                UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.IMGUIContainer>(root).ForEach(container => container.MarkDirtyRepaint());
            }
        }
        internal void Refresh() {
            plan = BootPlan.Catalog(Profile);
            issues.Clear();
            foreach (var profile in BootSettings.Current.profiles) {
                var checkedPlan = profile == Profile ? plan : BootPlan.Catalog(profile);
                issues.AddRange(checkedPlan.issues.Select(x => new BootValidationIssue {
                    Message = profile.name + ": " + x.Message, Profile = profile.id, Step = x.Step, Field = x.Field,
                    FixLabel = "Remove missing step override",
                    Fix = x.Step != null && !BootCatalog.editor.ContainsKey(x.Step) && profile.steps.Any(entry => entry.id == x.Step)
                        ? () => Change(BootSettings.Current, () => profile.steps.RemoveAll(entry => entry.id == x.Step)) : null
                }));
            }
            issues.AddRange(BootValidator.ConfigurationIssues());
            RequestRepaint();
        }
        public override void OnGUI(string searchContext) {
            plan ??= new BootPlan(Array.Empty<(string, BootStep)>());
            var settings = BootSettings.Current;
            using var scrollView = new EditorGUILayout.ScrollViewScope(scroll);
            scroll = scrollView.scrollPosition;
            using var page = SettingsPage.Begin();
            foreach (var issue in issues.ToArray()) {
                EditorGUILayout.HelpBox(issue.Message, MessageType.Error);
                if (GUILayout.Button(issue.Button)) ShowIssue(issue);
            }
            if (!AssetDatabase.Contains(settings)) {
                EditorGUILayout.HelpBox("Create project settings to save startup steps and the decision window.", MessageType.Info);
                if (GUILayout.Button("Create Bootstrap settings")) CreateAsset();
            }
            DrawProfiles(settings);
            using (var section = Section.Foldout("Bootstrap.Common", "Startup", "Scene owns scene loading. Configure its startup pair here when Scene is installed.")) {
                if (section.Open) {
                    Mark(null, nameof(BootSettings.customDecisionView));
                    var decision = (BootDecisionView)EditorGUI.ObjectField(FieldRect(new GUIContent("Custom Decision View", "Custom Decision View: optional UIDocument view shown in Player builds. Empty uses native dialogs on devices and UI Toolkit simulation in Editor.")), settings.customDecisionView, typeof(BootDecisionView), false);
                    if (decision != settings.customDecisionView) Change(settings, () => settings.customDecisionView = decision);
                    if (decision == null) EditorGUILayout.HelpBox("Empty uses the built-in view, the native dialog on devices.", MessageType.None);
                    Mark(null, nameof(BootSettings.decisionSortingOrder));
                    var decisionOrder = EditorGUI.IntField(FieldRect(new GUIContent("Decision sorting order", "Decision sorting order: default 32760. Applies to Editor simulation and custom UIDocument panels; native dialogs use OS ordering.")), settings.decisionSortingOrder);
                    if (decisionOrder != settings.decisionSortingOrder) Change(settings, () => settings.decisionSortingOrder = decisionOrder);
                    Mark(null, nameof(BootSettings.loadingSortingOrder));
                    var loadingOrder = EditorGUI.IntField(FieldRect(new GUIContent("Loading sorting order", "Loading sorting order: default 10000, in the boot/cover band.")), settings.loadingSortingOrder);
                    if (loadingOrder != settings.loadingSortingOrder) Change(settings, () => settings.loadingSortingOrder = loadingOrder);
                }
            }
            Mark(null, nameof(BootSettings.shaders));
            DrawShaders(settings);
            DrawRegisteredSteps();
            using (var section = Section.Foldout("Bootstrap.Report", "Latest run", "Includes unfinished attempts and background work.")) {
                if (section.Open) {
                    var report = BootstrapSdk.Report;
                    if (report == null) EditorGUILayout.LabelField("No run recorded in this Editor session.");
                    else {
                        EditorGUILayout.LabelField("Run profile", BootSettings.Current.profiles.FirstOrDefault(x => x.id == report.Profile.Guid)?.name ?? report.Profile.ToString(), Section.CutLabel);
                        var duration = Math.Max(.001, report.ElapsedSeconds);
                        EditorGUILayout.LabelField($"Timeline · 0–{duration:0.00}s", EditorStyles.boldLabel);
                        foreach (var attempt in report.Attempts) {
                            var end = attempt.Result != null ? attempt.Ended : Math.Max(attempt.Started, duration);
                            EditorGUILayout.LabelField($"{BootPageRules.Caption(attempt.Name ?? attempt.Step)} #{attempt.Attempt} · {(attempt.Background ? "Background" : "Blocking")}", EditorStyles.boldLabel);
                            var track = GUILayoutUtility.GetRect(0, 12, GUILayout.ExpandWidth(true));
                            if (Event.current.type is EventType.Repaint) {
                                EditorGUI.DrawRect(track, new Color(.5f, .5f, .5f, .15f));
                                var bar = new Rect(track.x + (float)(attempt.Started / duration) * track.width, track.y, Mathf.Max(1, (float)((end - attempt.Started) / duration) * track.width), track.height);
                                if (attempt.HasStarted) EditorGUI.DrawRect(bar, attempt.Result?.Outcome is BootOutcome.Failed ? new Color(.8f, .3f, .25f) : new Color(.25f, .6f, .85f));
                            }
                            EditorGUILayout.LabelField($"Start {(attempt.HasStarted ? attempt.Started.ToString("0.00") + "s" : "queued")} · end {(attempt.Result == null ? "pending" : attempt.Ended.ToString("0.00") + "s")} · {attempt.Result?.Outcome.ToString() ?? "Unfinished"}", Section.CutLabel);
                            EditorGUILayout.LabelField($"Wall {attempt.WallSeconds:0.00}s · active {attempt.ActiveSeconds:0.00}s", Section.CutLabel);
                            EditorGUILayout.LabelField($"Queue {attempt.QueueSeconds:0.00}s · player {attempt.UserSeconds:0.00}s · {attempt.ExecutionSource}", Section.CutLabel);
                            if (attempt.RootError != null) EditorGUILayout.LabelField("Root group", attempt.RootError, Section.CutLabel);
                            if (attempt.Result?.Failure is BootFailure failure) {
                                EditorGUILayout.LabelField($"{failure.Domain}/{failure.Code} · {failure.Phase}", Section.CutLabel);
                                EditorGUILayout.LabelField(failure.Title + ": " + failure.Message, EditorStyles.wordWrappedLabel);
                                if (failure.Exception != null) EditorGUILayout.LabelField(failure.Exception.ToString(), EditorStyles.wordWrappedLabel);
                            } else if (!string.IsNullOrEmpty(attempt.Result?.Reason)) EditorGUILayout.LabelField(attempt.Result.Reason, EditorStyles.wordWrappedLabel);
                            if (!string.IsNullOrEmpty(attempt.Result?.Source)) EditorGUILayout.LabelField("Result source", attempt.Result.Source, Section.CutLabel);
                        }
                        foreach (var error in report.Errors) EditorGUILayout.LabelField(error, EditorStyles.wordWrappedLabel);
                        if (GUILayout.Button("Apply measured weights to selected profile")) ApplyWeights(report);
                    }
                }
            }
            if (EditorApplication.isPlaying) RequestRepaint();
        }
        internal void ShowIssue(BootValidationIssue issue) {
            if (issue.Fix != null) { Run(issue.Fix); Refresh(); return; }
            if (issue.Profile != null && issue.Profile != profileId) { profileId = issue.Profile; Refresh(); }
            if (issue.Target is BootIssueTarget.BuildProfile) {
                if (!string.IsNullOrEmpty(issue.Asset)) Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(issue.Asset);
                EditorApplication.ExecuteMenuItem("File/Build Profiles");
            } else if (issue.Target is BootIssueTarget.Asset) {
                Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(issue.Asset);
                EditorGUIUtility.PingObject(Selection.activeObject);
            } else Select(issue.Step, issue.Field);
        }
        internal static void OpenStep(BootStep step) {
            var node = BootPlan.Catalog().nodes.FirstOrDefault(x => ReferenceEquals(x.step, step));
            if (node == null) throw new InvalidOperationException("The boot step is missing from the generated catalog.");
            pendingStep = node.id;
            SettingsService.OpenProjectSettings(Path);
            if (active != null) { active.Refresh(); active.Select(pendingStep ?? node.id); pendingStep = null; }
        }
        internal void Select(string step, string field = "Owner") {
            SessionState.SetBool("Bootstrap.Steps", true);
            selected = step; focus = (step ?? "Startup") + "." + field; navigate = true;
            GUIUtility.keyboardControl = 0;
            SessionState.SetBool(step == null ? (field is "Profiles" ? "Bootstrap.Profiles" : field is "SceneProfiles" ? "Bootstrap.SceneProfiles" : "Bootstrap.Common") : "Bootstrap.Step." + profileId + "." + step, true);
            if (step == null && field == nameof(BootSettings.shaders)) SessionState.SetBool("Bootstrap.Shaders", true);
            if (step != null) {
                var prefix = "Bootstrap.Step." + profileId + "." + step;
                if (field.StartsWith("Actions", StringComparison.Ordinal)) {
                    SessionState.SetBool(prefix + ".Actions", true);
                    foreach (BootAction action in Enum.GetValues(typeof(BootAction))) SessionState.SetBool(prefix + ".Action." + action, true);
                }
                if (field == "After") SessionState.SetBool(prefix + ".After", true);
                if (field.StartsWith("Stages", StringComparison.Ordinal)) {
                    SessionState.SetBool(prefix + ".Stages", true);
                    var node = plan.nodes.FirstOrDefault(x => x.id == step);
                    if (node != null && Profile != null) foreach (var stage in Profile.Resolve(step, node.step).Stages) {
                        SessionState.SetBool(prefix + ".Stages." + stage.Key, true);
                        SessionState.SetBool(prefix + ".Stages." + stage.Key + ".Text", true);
                    }
                }
            }
            RequestRepaint();
        }
        private void Mark(string step, string field) {
            var name = (step ?? "Startup") + "." + field;
            if (focus == (step ?? "Startup") + ".Stages" && field.StartsWith("Stages.", StringComparison.Ordinal)) focus = name;
            GUI.SetNextControlName(name);
            if (focus != name || Event.current.type is not EventType.Repaint) return;
            if (navigate) {
                scroll.y = Mathf.Max(0, GUILayoutUtility.GetLastRect().yMax - 20);
                navigate = false; RequestRepaint();
            } else { GUI.FocusControl(name); focus = null; }
        }
        private void ApplyWeights(BootReport report) {
            var missing = new List<string>();
            foreach (var node in plan.nodes) {
                var sample = report.Attempts.LastOrDefault(x => x.Step == node.id && x.ExecutionSource is not "EditorSimulation" && x.Result?.Outcome is BootOutcome.Succeeded && x.ActiveSeconds > 0 && !double.IsNaN(x.ActiveSeconds) && !double.IsInfinity(x.ActiveSeconds));
                if (sample == null) { missing.Add(node.step.Name); continue; }
                Change(BootSettings.Current, () => Profile.Edit(node.id, node.step).Weight = (float)sample.ActiveSeconds);
            }
            if (missing.Count > 0) Debug.Log("Bootstrap kept weights without valid measured active time: " + string.Join(", ", missing));
        }
        private void ChangeStep(BootNode node, BootStepSettings edited, Action action) {
            Change(BootSettings.Current, () => {
                action();
                var entry = Profile.steps.FirstOrDefault(x => x.id == node.id);
                if (entry == null) Profile.steps.Add(new BootProfileStep { id = node.id, settings = edited.Copy() });
            });
        }

        private readonly SectionRows registeredRows = new();
        private void DrawRegisteredSteps() {
            using var section = Section.Foldout("Bootstrap.Steps", "Registered steps", "Generated dependency order. Independent steps may overlap; execution order cannot be dragged.", padded: false, showArrow: plan.nodes.Count > 0, onFold: (open, all) => { if (all) foreach (var node in plan.nodes) SetStepExpanded(node, open); });
            if (!section.Open) return;
            var total = plan.nodes.Where(x => x.settings.Enabled && !x.settings.Background).Sum(x => (double)x.settings.Weight);
            registeredRows.Draw(plan.nodes.Count, i => {
                var node = plan.nodes[i];
                var state = node.settings.Enabled ? node.settings.Background ? "Background" : "Blocking" : "Disabled";
                if (ItemHeader("Bootstrap.Step." + profileId + "." + node.id, BootPageRules.Caption(node.step.Name), selected == node.id, state, onFold: (open, all) => { if (all) SetStepExpanded(node, open); })) DrawStep(node, total);
            }, "No steps registered.", marksFirstRow: true);
        }
        private void SetStepExpanded(BootNode node, bool open) {
            var prefix = "Bootstrap.Step." + profileId + "." + node.id;
            SessionState.SetBool(prefix, open);
            foreach (var list in new[] { "After", "Stages", "Actions" }) SessionState.SetBool(prefix + "." + list, open);
            foreach (var stage in node.settings.Stages) {
                SessionState.SetBool(prefix + ".Stages." + stage.Key, open);
                SessionState.SetBool(prefix + ".Stages." + stage.Key + ".Text", open);
            }
            foreach (BootAction action in Enum.GetValues(typeof(BootAction))) SessionState.SetBool(prefix + ".Action." + action, open);
        }
        private void DrawStep(BootNode node, double total) {
                ScriptUtility.Field(new GUIContent("Script", node.step.Owner), node.step.GetType());
                EditorGUILayout.LabelField("Owner", node.step.Owner, Section.CutLabel);
                EditorGUILayout.LabelField("Ready order", (plan.nodes.IndexOf(node) + 1).ToString() + " · independent steps may overlap", Section.CutLabel);
                if (Profile == null) return;
                var original = Profile.Resolve(node.id, node.step);
                Mark(node.id, "Owner");
                EditorGUILayout.LabelField("Profile", Profile.name, Section.CutLabel);
                EditorGUI.BeginChangeCheck();
                Mark(node.id, "Enabled");
                var enabled = EditorGUILayout.Toggle("Enabled", original.Enabled);
                Mark(node.id, "Background");
                var background = EditorGUILayout.Toggle("Background", original.Background);
                Mark(node.id, "Weight");
                var weight = EditorGUILayout.FloatField(new GUIContent("Weight", "Positive plan weight; this is not an estimated duration."), original.Weight);
                if (original.Enabled && !original.Background) EditorGUILayout.LabelField("Loading contribution", total > 0 ? (100d * original.Weight / total).ToString("0.#") + "%" : "Invalid weights");
                Mark(node.id, "SlowSeconds");
                var slow = EditorGUILayout.FloatField(new GUIContent("Slow warning (seconds)", "A warning flag only. It never retries, skips, or completes work."), original.SlowSeconds);
                Mark(node.id, "TimeLimit");
                var limit = EditorGUILayout.FloatField(new GUIContent("Time limit (seconds)", "Zero waits as long as the step needs. Past the limit the step fails and On failure decides what happens. Time in the background or waiting for the player does not count."), original.TimeLimit);
                if (EditorGUI.EndChangeCheck()) ChangeStep(node, original, () => { original.Enabled = enabled; original.Background = background; original.Weight = weight; original.SlowSeconds = slow; original.TimeLimit = limit; });
                Mark(node.id, nameof(BootStepSettings.OnFailure));
                ChoiceFieldUtility.Value(new GUIContent("On failure", "Ask the player opens the decision view with the recovery actions below. Continue lets the game start without the step; game code reads the outcome from the step's Result. Automatic asks for a blocking step and continues for a background step."),
                    new[] { (original.Background ? "Automatic (continue)" : "Automatic (ask the player)", BootFailureMode.Automatic), ("Ask the player", BootFailureMode.AskPlayer), ("Continue", BootFailureMode.Continue) }, original.OnFailure, value => ChangeStep(node, original, () => original.OnFailure = value));
                if (node.declaration.blockingSteps) EditorGUILayout.HelpBox("Gameplay handoff waits for every enabled blocking step. Configure startup requirements with Enabled and Background; dependencies are automatic. A blocking step cannot run after this handoff.", MessageType.Info);
                foreach (var dependency in node.dependencies.Where(x => !original.After.Contains(x.id))) EditorGUILayout.LabelField("Required", BootPageRules.Caption(dependency.step.Name), Section.CutLabel);
                DrawPredecessors(node, original);
                DrawStages(node, original);
                Mark(node.id, nameof(BootStepSettings.FailureTitle));
                var title = EditorGUILayout.TextField("Error title", original.FailureTitle);
                Mark(node.id, nameof(BootStepSettings.FailureMessage));
                var message = EditorGUILayout.TextField("Error message", original.FailureMessage);
                Mark(node.id, nameof(BootStepSettings.WaitingText));
                var waiting = EditorGUILayout.TextField("Player-wait text", original.WaitingText);
                if (title != original.FailureTitle || message != original.FailureMessage || waiting != original.WaitingText) ChangeStep(node, original, () => { original.FailureTitle = title; original.FailureMessage = message; original.WaitingText = waiting; });
                DrawActions(node, original);
                foreach (var editor in BootEditorCatalog.editors.Where(x => x.Supports(node.step))) editor.Draw(node.step);
                ChoiceFieldUtility.Value(new GUIContent("Editor simulation"), new[] { ("Normal", 0), ("Failure", 1), ("Slow", 2) }, EditorPrefs.GetInt("RiseOn.Bootstrap.Simulation." + node.id), value => EditorPrefs.SetInt("RiseOn.Bootstrap.Simulation." + node.id, value));
        }
        private Func<bool> CaptureProfilePick(BootSettings settings) {
            var revision = pickRevision;
            var profiles = settings.profiles;
            return () => ReferenceEquals(active, this) && revision == pickRevision && GUI.enabled && settings
                && settings == BootSettings.Current && ReferenceEquals(settings.profiles, profiles);
        }

        private void DrawProfiles(BootSettings settings) {
            using (new Section("Activation", "One profile configures the app's only boot run. Pack registrations are read-only.")) {
                var auto = EditorGUILayout.Toggle("Auto start", settings.autoStart);
                if (auto != settings.autoStart) Change(settings, () => settings.autoStart = auto);
                var choices = settings.profiles.Select(x => (x.name, x.id)).ToArray();
                var canPick = CaptureProfilePick(settings);
                var original = settings.defaultProfile;
                ChoiceFieldUtility.Value(new GUIContent("Unassigned scenes"), choices, original, value => {
                    if (!canPick() || settings.defaultProfile != original || !settings.profiles.Any(profile => profile.id == value)) return;
                    Change(settings, () => settings.defaultProfile = value);
                });
            }
            DrawProfileList(settings);
            using (var section = Section.Foldout("Bootstrap.ProfileKeys", "Profile keys", "Apply the typed API after reviewing profile membership and names.")) {
                if (section.Open) {
                    if (GUILayout.Button("Apply profile keys")) Run(() => BootProfilesFile.Apply());
                    if (GUILayout.Button("Preview renames")) Run(() => renamePreview = BootProfilesFile.PreviewRenames());
                    if (renamePreview != null) {
                        foreach (var path in renamePreview.Paths) EditorGUILayout.LabelField(path, EditorStyles.wordWrappedLabel);
                        if (GUILayout.Button("Refactor callers and apply keys")) Run(() => { BootProfilesFile.Apply(renamePreview); renamePreview = null; });
                    }
                    if (GUILayout.Button("Revert last keys and callers")) Run(BootProfilesFile.Revert);
                    EditorGUILayout.HelpBox("Schedule edits save immediately with Undo. Apply keys writes the typed API; Refactor also edits the previewed caller scripts. Revert restores the last applied files and leaves profile settings unchanged.", MessageType.Info);
                }
            }
            DrawSceneProfiles(settings);
            if (Profile != null) EditorGUILayout.LabelField(Profile.name + " / Registered steps", EditorStyles.boldLabel);
        }
        private static void Run(Action action) { try { action(); } catch (Exception error) { Debug.LogError("Bootstrap: " + error.Message); } }
        private void Change(UnityEngine.Object owner, Action action) {
            if (owner is BootSettings && !AssetDatabase.Contains(owner)) CreateAsset();
            Undo.RecordObject(owner, "Edit Bootstrap settings"); action(); EditorUtility.SetDirty(owner); DeferredSave.Request(owner); Refresh();
        }
        private static Rect FieldRect(GUIContent label) {
            return EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(), label, Section.CutLabel);
        }
        internal static void SceneField(string label, string path, Action<string> changed) {
            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            var picked = (SceneAsset)EditorGUI.ObjectField(FieldRect(new GUIContent(label, label + ": " + path)), scene, typeof(SceneAsset), false);
            if (picked != scene) changed(picked == null ? "" : AssetDatabase.GetAssetPath(picked));
        }
        internal static void CreateAsset() {
            var settings = BootSettings.Current;
            if (AssetDatabase.Contains(settings)) return;
            const string directory = BootstrapAction.SettingsDirectory;
            const string path = BootstrapAction.SettingsPath;
            if (System.IO.File.Exists(path)) throw new InvalidOperationException("A different asset already exists at " + path);
            System.IO.Directory.CreateDirectory(directory);
            AssetDatabase.Refresh();
            settings.hideFlags = HideFlags.None;
            AssetDatabase.CreateAsset(settings, path); AssetDatabase.SaveAssetIfDirty(settings);
        }

    }

    public static class BootSettingsNavigation {
        public static bool IsEnabled(BootStep step) {
            var entry = BootCatalog.editor.Values.FirstOrDefault(x => ReferenceEquals(x.factory(), step));
            return entry != null && BootSettings.Current.profiles.Any(profile => profile.Resolve(entry.id, step).Enabled);
        }
        // The caller supplies the generated registration id and its known SDK singleton.
        // Resolve preserves per-profile Enabled and default semantics without invoking catalog factories.
        public static bool IsEnabled(string registeredId, BootStep step) {
            return IsEnabled(registeredId, step, () => BootSettings.Current.profiles);
        }
        internal static bool IsEnabled(string registeredId, BootStep step, Func<IEnumerable<BootProfileSettings>> profiles) {
            if (step == null) throw new ArgumentNullException(nameof(step));
            return BootCatalog.editor.ContainsKey(registeredId)
                && profiles().Any(profile => profile.Resolve(registeredId, step).Enabled);
        }
        public static void Open(BootStep step) {
            if (step == null) throw new ArgumentNullException(nameof(step));
            BootSettingsProvider.OpenStep(step);
        }
        /// <summary>The one link a pack's settings page shows to its Boot step, directly under the page's issues.</summary>
        public static void DrawLink(BootStep step, string tooltip = "Order, progress and recovery of this pack's startup step.") {
            if (!GUILayout.Button(new GUIContent("Open Bootstrap", tooltip))) return;
            Open(step);
            GUIUtility.ExitGUI();
        }
    }

    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static class BootEditorCatalog {
        internal static readonly List<IBootStepEditor> editors = new();
        public static void Register(IBootStepEditor editor) { editors.Add(editor); }
    }
}