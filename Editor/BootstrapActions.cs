using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using RiseOn.Core.Editor;
using UnityEditor;

namespace RiseOn.Bootstrap.Editor {
    /// <summary>Headless adapters for the same creation and profile transaction used by settings UI.</summary>
    internal sealed class BootstrapAction : ICoreAction {
        internal const string Create = "bootstrap.settings.create";
        internal const string ApplyProfiles = "bootstrap.profiles.apply";
        internal const string SettingsDirectory = "Assets/RiseOn/Bootstrap/Resources";
        internal const string SettingsPath = SettingsDirectory + "/" + BootSettings.ResourcePath + ".asset";
        public ActionDescriptor Descriptor { get; }

        internal BootstrapAction(string id) {
            if (id != Create && id != ApplyProfiles) throw new ArgumentException("Unknown Bootstrap action.");
            Descriptor = new ActionDescriptor {
                id = id, kind = ActionKind.Mutation, headless = true, requiresRequestId = true,
                requiresRecompile = id == ApplyProfiles,
                description = id == Create ? "Create Bootstrap settings without replacing an existing asset" : "Apply Bootstrap profile keys without interactive caller analysis",
                sideEffects = id == Create ? "Creates Bootstrap settings and Unity metadata" : "Writes profile API, assembly definition, name mapping and apply checkpoint; Unity imports their metadata. Existing member renames/removals require the production refactor workflow."
            };
        }

        internal static string AuthoringState() => AssetDatabase.GetAssetPath(BootSettings.Current) + "\n" + EditorJsonUtility.ToJson(BootSettings.Current);

        public ActionPlan Preview(string inputJson) {
            ActionInput.Parse<EmptyActionInput>(inputJson);
            var changes = Prepare(out _);
            return new ActionPlan {
                actionId = Descriptor.id, inputJson = inputJson ?? "{}", revision = Revision.Current(),
                preparationJson = State(changes), changes = changes,
                requiresRecompile = Descriptor.requiresRecompile && changes.Count > 0,
                warnings = changes.Any(change => string.IsNullOrEmpty(change.afterHash))
                    ? new[] { "Unity-generated asset/metadata and the local apply checkpoint have no predicted after-hash. All possible output paths are listed." } : Array.Empty<string>()
            };
        }

        public ActionResult Apply(ActionPlan plan, string expectedRevision) {
            if (plan == null || plan.actionId != Descriptor.id || string.IsNullOrEmpty(expectedRevision)
                || plan.revision != expectedRevision || expectedRevision != Revision.Current()) return Stale();
            ActionInput.Parse<EmptyActionInput>(plan.inputJson);
            var changes = Prepare(out var profiles);
            // Includes transient (not yet persisted) authoring and the Library checkpoint,
            // which the project's file revision alone cannot represent.
            if (string.IsNullOrEmpty(plan.preparationJson) || plan.changes == null
                || plan.preparationJson != State(changes) || plan.preparationJson != State(plan.changes)) return Stale();
            if (changes.Count == 0) return new ActionResult { status = "noOp" };
            if (Descriptor.id == Create) BootSettingsProvider.CreateAsset();
            else BootProfilesFile.Apply(profiles);
            foreach (var change in changes) change.afterHash = File.Exists(change.path) ? Hash(File.ReadAllBytes(change.path)) : "";
            return new ActionResult { status = "applied", changed = true, changes = changes, requiresRecompile = Descriptor.requiresRecompile };
        }

        List<FileChange> Prepare(out BootProfilesFile.Preview profiles) {
            profiles = null;
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Change Bootstrap settings outside Play mode.");
            var owners = AssetDatabase.FindAssets("t:BootSettings").Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path.Replace('\\', '/').Contains("/Resources/") && Path.GetFileNameWithoutExtension(path) == BootSettings.ResourcePath).ToArray();
            if (owners.Length > 1) throw new InvalidOperationException("Keep exactly one Bootstrap settings asset in Resources before running this action.");
            var owner = AssetDatabase.GetAssetPath(BootSettings.Current);
            if (owners.Length == 1 && owner != owners[0]) throw new InvalidOperationException("Reload the Bootstrap settings asset before running this action.");
            if (!string.IsNullOrEmpty(owner) && (!owner.StartsWith("Assets/", StringComparison.Ordinal) || owners.Length != 1))
                throw new InvalidOperationException("Bootstrap settings must be a project-owned Resources asset.");
            var changes = new List<FileChange>();
            var importedPaths = new List<string>();
            if (Descriptor.id == Create) {
                if (!string.IsNullOrEmpty(owner)) return changes;
                if (File.Exists(SettingsPath) || System.IO.Directory.Exists(SettingsPath) || File.Exists(SettingsPath + ".meta"))
                    throw new InvalidOperationException("The Bootstrap settings path is occupied. Resolve the existing asset before creating settings.");
                changes.Add(Change(SettingsPath));
                importedPaths.Add(SettingsPath);
            } else {
                if (string.IsNullOrEmpty(owner)) throw new InvalidOperationException("Create Bootstrap settings before applying profile keys.");
                var entries = BootProfilesFile.Current();
                // Core's symbol analysis displays a cancelable progress dialog in a normal
                // Editor. Refuse before invoking it, even when no callers would be found.
                if (BootProfilesFile.Renames(entries).Length > 0 || BootProfilesFile.Applied().Any(applied => !entries.Any(entry => entry.id == applied.guid)))
                    throw new InvalidOperationException("Profile renames and removals require the production refactor workflow. Apply that change separately before using the headless action.");
                profiles = BootProfilesFile.PreviewRenames();
                if (profiles.removed.Length > 0) throw new InvalidOperationException("Remove profile usages before applying profile removals.");
                foreach (var output in BootProfilesFile.Outputs(entries)) {
                    importedPaths.Add(output.Key);
                    var change = Change(output.Key, Hash(output.Value));
                    if (change.beforeHash != change.afterHash) changes.Add(change);
                }
                if (profiles.Paths.Count > 0) throw new InvalidOperationException("Headless profile Apply cannot rewrite caller scripts.");
                if (changes.Count == 0) return changes;
                changes.Add(Change(BootProfilesFile.CheckpointPath));
            }
            AddMetadata(changes, importedPaths);
            return changes.OrderBy(change => change.path, StringComparer.Ordinal).ToList();
        }

        // AssetDatabase.Refresh imports both files and newly created parent folders.
        static void AddMetadata(List<FileChange> changes, IEnumerable<string> paths) {
            foreach (var output in paths) {
                var path = output;
                while (path.StartsWith("Assets/", StringComparison.Ordinal)) {
                    if (!File.Exists(path + ".meta") && !changes.Any(change => change.path == path + ".meta")) changes.Add(Change(path + ".meta"));
                    path = Path.GetDirectoryName(path)?.Replace('\\', '/') ?? "";
                }
            }
        }

        static FileChange Change(string path, string after = "") => new(path, File.Exists(path) ? Hash(File.ReadAllBytes(path)) : "", after, "write");
        string State(IEnumerable<FileChange> changes) => Hash(Encoding.UTF8.GetBytes(
            Descriptor.id + "\n" + AuthoringState() + "\n" +
            (File.Exists(BootProfilesFile.CheckpointPath) ? Hash(File.ReadAllBytes(BootProfilesFile.CheckpointPath)) : "") + "\n" +
            string.Join("\n", changes.Select(change => change.path + ":" + change.beforeHash + ":" + change.afterHash + ":" + change.operation))));
        internal static string Hash(byte[] bytes) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
        static ActionResult Stale() => new() { status = "stalePlan", errorCode = "stalePlan" };
    }
}