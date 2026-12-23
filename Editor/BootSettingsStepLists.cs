using System;
using System.Collections.Generic;
using System.Linq;
using RiseOn.Core.Editor;
using RiseOn.Core.Editor.SearchWindow;
using Sirenix.OdinInspector.Editor;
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
        // The step's pack owns these fields; the page only draws them and saves the result.
        private sealed class OptionsTree { internal BootStepOptions source; internal PropertyTree tree; }
        private readonly Dictionary<string, OptionsTree> optionTrees = new();
        private void DrawOptions(BootNode node, BootStepSettings settings) {
            if (settings.Options == null) return;
            var key = StepListKey(node, "Options");
            if (!optionTrees.TryGetValue(key, out var view) || view.source != settings.Options) {
                view?.tree.Dispose();
                // The tree edits a copy, so Undo records the saved options before they change.
                optionTrees[key] = view = new OptionsTree { source = settings.Options, tree = PropertyTree.Create(settings.Options.Copy()) };
            }
            Mark(node.id, nameof(BootStepSettings.Options));
            view.tree.BeginDraw(false);
            foreach (var property in view.tree.EnumerateTree(false)) property.Draw();
            view.tree.EndDraw();
            if (!view.tree.ApplyChanges()) return;
            var edited = ((BootStepOptions)view.tree.WeakTargets[0]).Copy();
            ChangeStep(node, settings, () => settings.Options = edited);
            // Keep drawing the same tree, so a text field keeps the keyboard.
            view.source = Profile.Resolve(node.id, node.step).Options;
        }
        private void ReleaseOptions() {
            foreach (var view in optionTrees.Values) view.tree.Dispose();
            optionTrees.Clear();
        }
    }
}