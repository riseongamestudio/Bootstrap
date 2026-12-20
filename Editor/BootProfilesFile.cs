using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RiseOn.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Bootstrap.Editor {
    internal static class BootProfilesFile {
        private static readonly System.Collections.Generic.HashSet<string> keywords = new(("__arglist __makeref __reftype __refvalue abstract as base bool break byte case catch char checked class const continue decimal default delegate do double else enum event explicit extern false finally fixed float for foreach goto if implicit in int interface internal is lock long namespace new null object operator out override params private protected public readonly ref return sbyte sealed short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked unsafe ushort using virtual void volatile while").Split(' '));
        internal const string MappingPath = "ProjectSettings/RiseOnBootProfileNames.json";
        internal const string CheckpointPath = "Library/RiseOn/Bootstrap/Revert.json";
        [Serializable] internal sealed class Name { public string guid; public string name; }
        [Serializable] private sealed class Mapping { public Name[] names; }
        [Serializable] private sealed class FileState { public string path; public string before; public string after; }
        [Serializable] private sealed class Checkpoint { public FileState[] files; }
        internal sealed class Preview {
            internal System.Collections.Generic.IReadOnlyList<string> Paths => callers?.Paths ?? Array.Empty<string>();
            internal BootProfileSettings[] entries;
            internal string mapping;
            internal string code;
            internal CodeRename.Plan callers;
            internal string[] removed;
            internal (string From, string To)[] renames;
        }
        internal const string Directory = "Assets/RiseOn/Bootstrap/Generated";
        internal const string CodePath = Directory + "/BootProfiles.g.cs";
        internal const string AssemblyPath = Directory + "/RiseOn.Bootstrap.Generated.asmdef";
        internal static BootProfileSettings[] Current() {
            var entries = BootSettings.Current.profiles.ToArray();
            foreach (var profile in entries) {
                if (!System.Guid.TryParseExact(profile.id, "N", out _)) throw new InvalidOperationException("Invalid profile GUID: " + profile.name);
                if (!System.Text.RegularExpressions.Regex.IsMatch(profile.name ?? "", "^[A-Za-z_][A-Za-z0-9_]*$") || keywords.Contains(profile.name) || profile.name is "BootProfiles") throw new InvalidOperationException("Choose a unique C# identifier for profile " + profile.name + ".");
            }
            if (entries.Select(x => x.id).Distinct().Count() != entries.Length || entries.Select(x => x.name).Distinct().Count() != entries.Length) throw new InvalidOperationException("Profile names and GUIDs must be unique.");
            return entries;
        }
        internal static Name[] Applied() { return File.Exists(MappingPath) ? JsonUtility.FromJson<Mapping>(File.ReadAllText(MappingPath)).names : Array.Empty<Name>(); }
        private static string Fingerprint(BootProfileSettings[] entries) { return string.Join("|", entries.Select(x => x.id + ":" + x.name)); }
        internal static bool Pending() {
            var entries = BootSettings.Current.profiles.ToArray();
            if (!File.Exists(CodePath) && !File.Exists(MappingPath)) return entries.Length is not 1 || entries[0].id is not BootProfileId.DefaultGuid || entries[0].name is not "Default";
            return !File.Exists(CodePath) || !File.Exists(MappingPath) || Fingerprint(entries) != string.Join("|", Applied().Select(x => x.guid + ":" + x.name)) || File.ReadAllText(CodePath) != Render(entries).Replace("\n", "\r\n");
        }
        internal static void DiscardKeys() {
            var settings = BootSettings.Current;
            var applied = File.Exists(MappingPath) ? Applied() : new[] { new Name { guid = BootProfileId.DefaultGuid, name = "Default" } };
            var added = settings.profiles.Where(profile => !applied.Any(x => x.guid == profile.id)).ToArray();
            foreach (var profile in added) {
                if (settings.defaultProfile == profile.id || settings.scenes.Any(x => x.profile == profile.id))
                    throw new InvalidOperationException("Remove scene bindings and choose a different unassigned-scene profile before discarding added profile " + profile.name + ".");
            }
            Undo.RecordObject(settings, "Discard unapplied profile keys");
            var restored = applied.Select(entry => {
                var profile = settings.profiles.FirstOrDefault(x => x.id == entry.guid) ?? new BootProfileSettings { id = entry.guid };
                profile.name = entry.name;
                return profile;
            }).ToList();
            settings.profiles = restored;
            EditorUtility.SetDirty(settings); DeferredSave.Request(settings);
        }
        private static string Render(BootProfileSettings[] entries) {
            return "// Generated by Bootstrap. Apply profile keys in Project Settings.\nusing RiseOn.Bootstrap;\n\npublic static class BootProfiles {\n" + string.Join("\n", entries.Select(x => "    public static readonly BootProfileId " + x.name + " = new BootProfileId(\"" + x.id + "\");")) + "\n}";
        }
        private static byte[] Encode(string path, string content) {
            var bytes = System.Text.Encoding.UTF8.GetBytes(content.TrimEnd('\r', '\n').Replace("\r\n", "\n").Replace("\n", "\r\n"));
            return path.EndsWith(".cs", StringComparison.Ordinal) ? new byte[] { 239, 187, 191 }.Concat(bytes).ToArray() : bytes;
        }
        // Preview and production Apply share exact bytes, including BOM and line endings.
        internal static System.Collections.Generic.IReadOnlyDictionary<string, byte[]> Outputs(BootProfileSettings[] entries) =>
            new System.Collections.Generic.Dictionary<string, byte[]> {
                [CodePath] = Encode(CodePath, Render(entries)),
                [AssemblyPath] = Encode(AssemblyPath, "{\n  \"name\": \"RiseOn.Bootstrap.Generated\",\n  \"references\": [\"RiseOn.Bootstrap\"],\n  \"defineConstraints\": [\"ODIN_INSPECTOR_4_1\"],\n  \"autoReferenced\": true\n}"),
                [MappingPath] = Encode(MappingPath, JsonUtility.ToJson(new Mapping { names = entries.Select(entry => new Name { guid = entry.id, name = entry.name }).ToArray() }, true))
            };
        internal static void CheckRemoval(string id) {
            if (BootSettings.Current.defaultProfile == id || BootSettings.Current.scenes.Any(x => x.profile == id)) throw new InvalidOperationException("Remove scene bindings and choose a different unassigned-scene profile first.");
            var entry = Applied().FirstOrDefault(x => x.guid == id);
            var type = AppDomain.CurrentDomain.GetAssemblies().SingleOrDefault(assembly => assembly.GetName().Name is "RiseOn.Bootstrap.Generated")?.GetType("BootProfiles");
            if (entry == null) return;
            if (type == null) throw new InvalidOperationException("Compile the applied BootProfiles API before removing a profile.");
            var paths = CodeRename.Preview(type, new[] { (entry.name, "__Removed_" + entry.name) }).Paths;
            if (paths.Count > 0) throw new InvalidOperationException("Remove profile usages first:\n" + string.Join("\n", paths));
        }
        internal static (string From, string To)[] Renames(BootProfileSettings[] entries) {
            var applied = Applied().ToDictionary(item => item.guid, item => item.name);
            return entries.Where(entry => applied.TryGetValue(entry.id, out var name) && name != entry.name)
                .Select(entry => (applied[entry.id].TrimStart('@'), entry.name.TrimStart('@'))).ToArray();
        }
        internal static Preview PreviewRenames() {
            var entries = Current().Select(x => new BootProfileSettings { id = x.id, name = x.name }).ToArray();
            var renames = Renames(entries);
            var removed = Applied().Where(item => !entries.Any(entry => entry.id == item.guid)).Select(item => item.name.TrimStart('@')).ToArray();
            var type = AppDomain.CurrentDomain.GetAssemblies().SingleOrDefault(assembly => assembly.GetName().Name is "RiseOn.Bootstrap.Generated")?.GetType("BootProfiles");
            if ((renames.Length > 0 || removed.Length > 0) && type == null) throw new InvalidOperationException("Compile the last applied BootProfiles API before previewing renames or removals.");
            var callers = type == null ? null : CodeRename.Preview(type, renames);
            var usages = type == null ? Array.Empty<string>() : CodeRename.Preview(type, removed.Select(name => (name, "__Removed_" + name)).ToArray()).Paths.Where(path => Path.GetFullPath(path) != Path.GetFullPath(CodePath)).ToArray();
            return new Preview { entries = entries, mapping = Bytes(MappingPath), code = Bytes(CodePath), callers = callers, removed = usages, renames = renames };
        }
        internal static bool Apply(Preview preview = null) {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Apply the catalog outside Play mode.");
            var entries = Current();
            var renames = Renames(entries);
            if (preview == null) {
                if (renames.Length > 0) throw new InvalidOperationException("Profile members were renamed. Use Preview renames, then Refactor and Apply.");
                preview = PreviewRenames();
            }
            if (Fingerprint(entries) != Fingerprint(preview.entries) || Bytes(MappingPath) != preview.mapping || Bytes(CodePath) != preview.code)
                throw new InvalidOperationException("Profile preview is stale. Preview again before applying.");
            if (preview.removed.Length > 0) throw new InvalidOperationException("Remove these profile usages before applying:\n" + string.Join("\n", preview.removed));
            var output = Outputs(entries);
            var files = output.Keys
                .Concat(preview.callers?.Paths ?? Array.Empty<string>()).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).Select(path => new FileState { path = path, before = Bytes(path) }).ToArray();
            var checkpoint = new Checkpoint { files = files };
            AssetDatabase.StartAssetEditing();
            try {
                if (preview.callers != null) CodeRename.Apply(preview.callers);
                System.IO.Directory.CreateDirectory(Directory);
                foreach (var entry in output) if (!File.Exists(entry.Key) || !File.ReadAllBytes(entry.Key).SequenceEqual(entry.Value)) File.WriteAllBytes(entry.Key, entry.Value);
                foreach (var file in files) file.after = Bytes(file.path);
                if (files.All(file => file.before == file.after)) return false;
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(CheckpointPath));
                File.WriteAllText(CheckpointPath, JsonUtility.ToJson(checkpoint));
            } catch {
                foreach (var file in files) Restore(file.path, file.before);
                throw;
            } finally { AssetDatabase.StopAssetEditing(); AssetDatabase.Refresh(); }
            return true;
        }
        internal static string RevertProblem() {
            if (!File.Exists(CheckpointPath)) return "This machine has no Profile apply checkpoint.";
            var checkpoint = JsonUtility.FromJson<Checkpoint>(File.ReadAllText(CheckpointPath));
            var changed = checkpoint.files.Where(file => Bytes(file.path) != file.after).Select(file => file.path).ToArray();
            return changed.Length is 0 ? null : "Files changed since Apply; Revert would overwrite edits:\n" + string.Join("\n", changed);
        }
        internal static void Revert() {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Revert the catalog outside Play mode.");
            var problem = RevertProblem();
            if (problem != null) throw new InvalidOperationException(problem);
            var checkpoint = JsonUtility.FromJson<Checkpoint>(File.ReadAllText(CheckpointPath));
            AssetDatabase.StartAssetEditing();
            try {
                foreach (var file in checkpoint.files) Restore(file.path, file.before);
                File.Delete(CheckpointPath);
            } finally { AssetDatabase.StopAssetEditing(); AssetDatabase.Refresh(); }
        }
        private static string Bytes(string path) { return File.Exists(path) ? Convert.ToBase64String(File.ReadAllBytes(path)) : null; }
        private static void Restore(string path, string bytes) { if (bytes == null) File.Delete(path); else File.WriteAllBytes(path, Convert.FromBase64String(bytes)); }
    }
}