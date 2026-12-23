using System;
using System.Collections.Generic;
using System.Linq;
using RiseOn.Core.Editor;
using RiseOn.Core.Editor.SearchWindow;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Bootstrap.Editor {
    internal sealed partial class BootSettingsProvider {
        private readonly Dictionary<string, SectionRows> stepRows = new();
        private SectionRows Rows(string key) {
            if (!stepRows.TryGetValue(key, out var rows)) stepRows.Add(key, rows = new SectionRows());
            return rows;
        }
        private string StepListKey(BootNode node, string suffix) => "Bootstrap.Step." + profileId + "." + node.id + "." + suffix;
        private void DrawPredecessors(BootNode node, BootStepSettings settings) {
            var key = StepListKey(node, "After");
            var profile = Profile;
            var revision = pickRevision;
            var choices = plan.nodes.Where(x => x != node && !node.dependencies.Contains(x))
                .Select(x => new SearchChoice<string>(BootPageRules.Caption(x.step.Name), x.id)).ToArray();
            using var section = Section.Foldout(key, "After", "Additional predecessors. Required pack dependencies remain automatic.", buttons: 1, padded: false, showArrow: settings.After.Count > 0);
            Mark(node.id, "After");
            SectionRows.AddButton(section, 0, "predecessor", choices, id => {
                if (!ReferenceEquals(active, this) || revision != pickRevision || !GUI.enabled || Profile != profile || !plan.nodes.Contains(node)) return;
                if (settings.After.Contains(id) || !plan.nodes.Any(item => item.id == id && item != node)) return;
                ChangeStep(node, settings, () => settings.After.Add(id));
                SessionState.SetBool(key, true);
            });
            if (!section.Open) return;
            Rows(key).Draw(settings.After.Count, i => {
                Mark(node.id, "After");
                EditorGUILayout.LabelField(BootPageRules.Caption(plan.nodes.FirstOrDefault(x => x.id == settings.After[i])?.step.Name ?? "Missing step"), Section.CutLabel);
            }, "No additional predecessors.",
                (from, to) => ChangeStep(node, settings, () => BootPageRules.Move(settings.After, from, to)),
                i => ChangeStep(node, settings, () => settings.After.RemoveAt(i)), "Remove predecessor");
        }
        private void DrawStages(BootNode node, BootStepSettings settings) {
            var key = StepListKey(node, "Stages");
            var profile = Profile;
            var revision = pickRevision;
            var missing = node.declaration.stages.Where(x => !settings.Stages.Any(s => s.Key == x.Key))
                .Select(x => new SearchChoice<string>(ObjectNames.NicifyVariableName(x.Key), x.Key)).ToArray();
            using var section = Section.Foldout(key, "Stages", "Stage identities and execution order belong to the registering pack.", buttons: 1, padded: false, showArrow: settings.Stages.Count > 0, onFold: (open, all) => { if (all) foreach (var stage in settings.Stages) { SessionState.SetBool(key + "." + stage.Key, open); SessionState.SetBool(key + "." + stage.Key + ".Text", open); } });
            Mark(node.id, "Stages");
            SectionRows.AddButton(section, 0, "stage settings", missing, id => {
                if (!ReferenceEquals(active, this) || revision != pickRevision || !GUI.enabled || Profile != profile || !plan.nodes.Contains(node)) return;
                if (settings.Stages.Any(stage => stage.Key == id) || !node.declaration.stages.Any(stage => stage.Key == id)) return;
                ChangeStep(node, settings, () => settings.Stages.Add(new(id, ObjectNames.NicifyVariableName(id))));
                SessionState.SetBool(key, true);
            });
            if (!section.Open) return;
            BootStageSettings removing = null;
            Rows(key).Draw(settings.Stages.Count, i => {
                var stage = settings.Stages[i];
                if (!node.declaration.stages.Any(value => value.Key == stage.Key)) {
                    if (GUILayout.Button("Remove undeclared stage " + stage.Key)) removing = stage;
                    return;
                }
                if (!ItemHeader(key + "." + stage.Key, ObjectNames.NicifyVariableName(stage.Key), false, onFold: (open, all) => { if (all) SessionState.SetBool(key + "." + stage.Key + ".Text", open); })) return;
                Mark(node.id, "Stages." + stage.Key + ".Weight");
                var weight = EditorGUILayout.FloatField("Stage weight", stage.Weight);
                if (weight != stage.Weight) ChangeStep(node, settings, () => stage.Weight = weight);
                DrawStageText(node, settings, stage);
            }, "No stage settings.", marksFirstRow: true);
            if (removing != null) ChangeStep(node, settings, () => settings.Stages.Remove(removing));
        }
        private void DrawStageText(BootNode node, BootStepSettings settings, BootStageSettings stage) {
            var key = StepListKey(node, "Stages." + stage.Key + ".Text");
            using var section = Section.Foldout(key, "Status text", "Text choices keep their configured order.", buttons: 1, padded: false, showArrow: stage.Text.Count > 0);
            Mark(node.id, "Stages." + stage.Key + ".Add");
            SectionRows.AddButton<object>(section, 0, "status text", null, _ => {
                ChangeStep(node, settings, () => stage.Text.Add(""));
                SessionState.SetBool(key, true);
            });
            if (!section.Open) return;
            Rows(key).Draw(stage.Text.Count, i => {
                Mark(node.id, "Stages." + stage.Key + ".Text." + i);
                var text = EditorGUILayout.TextField(stage.Text[i]);
                if (text != stage.Text[i]) ChangeStep(node, settings, () => stage.Text[i] = text);
                var profile = Profile;
                var originalText = stage.Text[i];
                ContextMenu(GUILayoutUtility.GetLastRect(), menu => menu.AddItem(new GUIContent("Duplicate"), false, () => {
                    if (!ReferenceEquals(active, this) || !GUI.enabled || Profile != profile || i >= stage.Text.Count || stage.Text[i] != originalText) return;
                    ChangeStep(node, settings, () => stage.Text.Insert(i + 1, originalText));
                }));
            }, "Add status text.",
                (from, to) => ChangeStep(node, settings, () => BootPageRules.Move(stage.Text, from, to)),
                i => ChangeStep(node, settings, () => stage.Text.RemoveAt(i)), "Remove status text");
        }
        private void DrawActions(BootNode node, BootStepSettings settings) {
            var profile = Profile;
            var key = StepListKey(node, "Actions");
            using var section = Section.Foldout(key, "Recovery actions", "The choices the player gets when this step fails. Retry shows only when the step can run again. Continue and Skip start the game without the step; steps that need it are skipped, unless the pack has its own way to go on.", buttons: 1, padded: false,
                showArrow: settings.Actions.Count > 0, onFold: (open, all) => { if (all) foreach (var action in settings.Actions) SessionState.SetBool(StepListKey(node, "Action." + action), open); });
            var missing = ((BootAction[])Enum.GetValues(typeof(BootAction))).Where(action => !settings.Actions.Contains(action)).Select(action => new SearchChoice<BootAction>(action.ToString(), action)).ToArray();
            var revision = pickRevision;
            SectionRows.AddButton(section, 0, "recovery action", missing, action => { if (!ReferenceEquals(active, this) || revision != pickRevision || !GUI.enabled || Profile != profile || !plan.nodes.Contains(node) || settings.Actions.Contains(action)) return; ChangeStep(node, settings, () => settings.Actions.Add(action)); SessionState.SetBool(key, true); });
            if (!section.Open) return;
            var actions = settings.Actions.ToArray();
            Rows(key).Draw(actions.Length, i => {
                var action = actions[i];
                Mark(node.id, "Actions");
                if (!ItemHeader(StepListKey(node, "Action." + action), action.ToString(), true)) return;
                Mark(node.id, "Actions." + action + ".Label");
                var text = EditorGUILayout.TextField("Button label", settings.Label(action));
                if (text != settings.Label(action)) ChangeStep(node, settings, () => {
                    if (action is BootAction.Retry) settings.RetryText = text;
                    else if (action is BootAction.Continue) settings.ContinueText = text;
                    else settings.SkipText = text;
                });
            }, "No recovery actions permitted.", remove: i => ChangeStep(node, settings, () => settings.Actions.Remove(actions[i])), removeTooltip: "Remove the recovery action", marksFirstRow: true);
        }

    }
}