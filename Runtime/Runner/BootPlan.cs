using System;
using System.Collections.Generic;
using System.Linq;

namespace RiseOn.Bootstrap {
    internal sealed class BootNode {
        internal string id;
        internal BootStep step;
        internal BootStepSettings settings;
        internal BootDeclaration declaration;
        // Every step this one waits for, and those of them it cannot work without.
        internal readonly List<BootNode> dependencies = new(), required = new();
        // Steps this one requires only because they extend another step it requires, with that step.
        internal readonly Dictionary<BootNode, BootNode> pulledBy = new();
    }
    internal sealed class BootPlan {
        internal readonly List<BootNode> nodes = new();
        internal readonly List<string> errors = new();
        internal readonly List<(string Message, string Step, string Field)> issues = new();
        internal void AddError(string message, string step = null, string field = "Owner") {
            errors.Add(message); issues.Add((message, step, field));
        }

        internal BootPlan(IEnumerable<(string Id, BootStep Step)> entries, BootProfileSettings profile = null) {
            foreach (var entry in entries) {
                if (string.IsNullOrWhiteSpace(entry.Id) || nodes.Any(x => x.id == entry.Id || ReferenceEquals(x.step, entry.Step))) {
                    AddError($"Duplicate or empty registration: {entry.Id}", entry.Id); continue;
                }
                try {
                    var node = new BootNode { id = entry.Id, step = entry.Step, settings = (profile?.Resolve(entry.Id, entry.Step) ?? entry.Step.CreateDefaults()).Copy(), declaration = new() };
                    entry.Step.Declare(node.declaration);
                    nodes.Add(node);
                } catch (Exception exception) { AddError($"{entry.Id}: {exception.Message}", entry.Id); }
            }
            if (profile != null) {
                foreach (var group in profile.steps.GroupBy(x => x.id)) {
                    if (group.Count() > 1) AddError("Duplicate profile step: " + group.Key, group.Key);
                    if (!nodes.Any(x => x.id == group.Key)) AddError("Profile references an uninstalled step: " + group.Key, group.Key);
                }
            }
            foreach (var node in nodes) {
                foreach (var required in node.declaration.required.Concat(node.declaration.extended)) {
                    var dependency = nodes.FirstOrDefault(x => ReferenceEquals(x.step, required));
                    if (dependency == null) AddError($"{node.id}: required step is missing ({required.Name}).", node.id, "After");
                    else { node.dependencies.Add(dependency); node.required.Add(dependency); }
                }
                foreach (var after in node.declaration.after) {
                    var dependency = nodes.FirstOrDefault(x => ReferenceEquals(x.step, after));
                    if (dependency == null || !dependency.settings.Enabled || dependency.settings.Background && !node.settings.Background) continue;
                    if (!node.dependencies.Contains(dependency)) node.dependencies.Add(dependency);
                }
                foreach (var after in node.settings.After) {
                    var dependency = nodes.FirstOrDefault(x => x.id == after);
                    if (dependency == null) AddError($"{node.id}: configured predecessor is missing ({after}).", node.id, "After");
                    else if (!node.dependencies.Contains(dependency)) node.dependencies.Add(dependency);
                }
                if (node.declaration.blockingSteps) {
                    foreach (var dependency in nodes.Where(x => x != node && x.settings.Enabled && !x.settings.Background))
                        if (!node.dependencies.Contains(dependency)) node.dependencies.Add(dependency);
                    if (node.settings.Enabled && node.settings.Background) AddError($"{node.id}: a gameplay handoff must be blocking.", node.id, "Background");
                }
            }
            foreach (var node in nodes) PullExtensions(node, nodes);
            foreach (var node in nodes) Validate(node);
            var visited = new HashSet<BootNode>();
            var path = new List<BootNode>();
            foreach (var node in nodes) Visit(node, visited, path, this);

            if (errors.Count is 0) {
                var ordered = new List<BootNode>();
                visited.Clear();
                foreach (var node in nodes) Order(node, visited, ordered);
                nodes.Clear(); nodes.AddRange(ordered);
            }

            // Extensions of one step do not pull each other in: they declare Extends, not Requires.
            static void PullExtensions(BootNode node, List<BootNode> nodes) {
                var bases = nodes.Where(x => node.declaration.required.Contains(x.step)).ToList();
                for (var i = 0; i < bases.Count; i++) {
                    foreach (var extension in nodes) {
                        if (extension == node || node.required.Contains(extension) || !extension.declaration.extended.Contains(bases[i].step)) continue;
                        if (!extension.settings.Enabled || extension.settings.Background && !node.settings.Background) continue;
                        node.required.Add(extension); node.pulledBy.Add(extension, bases[i]); bases.Add(extension);
                        if (!node.dependencies.Contains(extension)) node.dependencies.Add(extension);
                    }
                }
            }

            static void Order(BootNode node, HashSet<BootNode> visited, List<BootNode> ordered) {
                if (!visited.Add(node)) return;
                foreach (var dependency in node.dependencies) Order(dependency, visited, ordered);
                ordered.Add(node);
            }

            static void Visit(BootNode node, HashSet<BootNode> visited, List<BootNode> path, BootPlan plan) {
                if (path.Contains(node)) {
                    var cycle = path.Skip(path.IndexOf(node)).Append(node).ToList();
                    plan.AddError("Dependency cycle: " + string.Join(" -> ", cycle.Select((x, i) => i > 0 && cycle[i - 1].pulledBy.TryGetValue(x, out var origin) ? $"{x.id} (extends {origin.id}, which {cycle[i - 1].id} requires)" : x.id)), node.id, "After");
                    return;
                }
                if (!visited.Add(node)) return;
                path.Add(node);
                foreach (var dependency in node.dependencies) Visit(dependency, visited, path, plan);
                path.RemoveAt(path.Count - 1);
            }
        }
        internal static BootPlan Catalog(BootProfileSettings profile = null) {
            var entries = new List<(string, BootStep)>();
            var constructionErrors = new List<(string Message, string Step)>();
            foreach (var entry in BootCatalog.editor.Values) {
                try { entries.Add((entry.id, entry.factory() ?? throw new InvalidOperationException("Factory returned null."))); }
                catch (Exception exception) { constructionErrors.Add((entry.id + ": step construction failed (" + exception.GetType().Name + ").", entry.id)); }
            }
            var plan = new BootPlan(entries, profile);
            foreach (var error in constructionErrors) plan.AddError(error.Message, error.Step);
            foreach (var error in BootCatalog.errors) plan.AddError(error);
            return plan;
        }
        private void Validate(BootNode node) {
            var settings = node.settings;
            void Error(string message, string field = "Owner") { AddError($"{node.id}: {message}", node.id, field); }
            if (!Positive(settings.Weight)) Error("Weight must be positive and finite.", "Weight");
            if (!Positive(settings.SlowSeconds)) Error("Slow threshold must be positive and finite.", "SlowSeconds");
            if (settings.TimeLimit is not 0 && !Positive(settings.TimeLimit)) Error("Time limit must be zero or a positive, finite number of seconds.", nameof(BootStepSettings.TimeLimit));
            if (string.IsNullOrWhiteSpace(settings.WaitingText)) Error("Player-wait text is required.", nameof(BootStepSettings.WaitingText));
            if (node.dependencies.Contains(node)) Error("A step cannot depend on itself.", "After");
            if (settings.After.Distinct().Count() != settings.After.Count) Error("Duplicate optional predecessor.", "After");
            foreach (var dependency in node.dependencies) {
                if (settings.Enabled && !dependency.settings.Enabled) Error($"Enabled step requires disabled step {dependency.id}.", "After");
                if (settings.Enabled && !settings.Background && dependency.settings.Background) Error($"Blocking step waits for background step {dependency.id}.", "Background");
            }
            if (node.declaration.stages.Count is 0) Error("Declare a nonempty stage enum.", "Owner");
            if (node.declaration.stages.Select(x => x.value).Distinct().Count() != node.declaration.stages.Count) Error("Stage enum values must be unique.", "Owner");
            if (settings.Stages.Select(x => x.Key).Distinct().Count() != settings.Stages.Count) Error("Duplicate stage settings.", "Stages");
            foreach (var stage in node.declaration.stages) {
                var value = settings.Stages.FirstOrDefault(x => x.Key == stage.Key);
                if (value == null) { Error($"Missing stage settings: {stage.Key}.", "Stages"); continue; }
                if (!Positive(value.Weight)) Error($"Stage {stage.Key}: weight must be positive and finite.", "Stages." + stage.Key + ".Weight");
                if (value.Text.Count is 0) Error($"Stage {stage.Key}: text is required.", "Stages." + stage.Key + ".Add");
                for (var i = 0; i < value.Text.Count; i++) if (string.IsNullOrWhiteSpace(value.Text[i])) Error($"Stage {stage.Key}: text is required.", "Stages." + stage.Key + ".Text." + i);
            }
            if (settings.Stages.Any(x => !node.declaration.stages.Any(s => s.Key == x.Key))) Error("Settings contain an undeclared stage.", "Stages");
            try {
                foreach (var message in node.step.ValidateProfile(settings, step => nodes.FirstOrDefault(x => ReferenceEquals(x.step, step))?.settings)) Error(message);
                if (settings.Enabled) foreach (var message in node.step.Validate()) Error(message);
                if (settings.Enabled && settings.Options != null) foreach (var message in settings.Options.Validate()) Error(message, nameof(BootStepSettings.Options));
            }
            catch (Exception exception) { Error("Step validation failed: " + exception.Message); }
        }
        internal static bool Positive(float value) { return value > 0 && !float.IsNaN(value) && !float.IsInfinity(value); }
    }
}