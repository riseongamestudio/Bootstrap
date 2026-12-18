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
            var choices = plan.nodes.Where(x => x != node && !node.dependencies.Contains(x))
                .Select(x => new SearchChoice<string>(BootPageRules.Caption(x.step.Name), x.id)).ToArray();
            using var section = Section.Foldout(key, "After", "Additional predecessors. Required pack dependencies remain automatic.", buttons: 1, padded: false, showArrow: settings.After.Count > 0);
            Mark(node.id, "After");
            SectionRows.AddButton(section, 0, "predecessor", choices, id => {
                if (!ReferenceEquals(active, this) || Profile != profile) return;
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
            var missing = node.declaration.stages.Where(x => !settings.Stages.Any(s => s.Key == x.Key))
                .Select(x => new SearchChoice<string>(ObjectNames.NicifyVariableName(x.Key), x.Key)).ToArray();
            using var section = Section.Foldout(key, "Stages", "Stage identities and execution order belong to the registering pack.", buttons: 1, padded: false, showArrow: settings.Stages.Count > 0);
            Mark(node.id, "Stages");
            SectionRows.AddButton(section, 0, "stage settings", missing, id => {
                if (!ReferenceEquals(active, this) || Profile != profile) return;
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
                using var item = Section.Foldout(key + "." + stage.Key, ObjectNames.NicifyVariableName(stage.Key), "Stage settings: " + stage.Key);
                if (!item.Open) return;
                Mark(node.id, "Stages." + stage.Key + ".Weight");
                var weight = EditorGUILayout.FloatField("Stage weight", stage.Weight);
                if (weight != stage.Weight) ChangeStep(node, settings, () => stage.Weight = weight);
                DrawStageText(node, settings, stage);
            }, "No stage settings.");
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
            }, "Add status text.",
                (from, to) => ChangeStep(node, settings, () => BootPageRules.Move(stage.Text, from, to)),
                i => ChangeStep(node, settings, () => stage.Text.RemoveAt(i)), "Remove status text");
        }
    }
}