using System;
using System.Collections.Generic;
using System.Linq;

namespace RiseOn.Bootstrap.Editor {
    // Shared by the list's buttons and context menus. Identity and schedule edits stay separate.
    internal static class BootSettingsAuthoring {
        internal static bool IsValidStepName(string name) {
            if (name == null || !System.Text.RegularExpressions.Regex.IsMatch(name, "\\A[A-Za-z_][A-Za-z0-9_]*\\z")) return false;
            // These names collide with generated overrides or namespace roots used by both
            // templates and the catalog generator. Reject before writing either script.
            if (name is "CreateDefaults" or "Declare" or "ExecuteAsync" or "System" or "RiseOn" or "UnityEngine" or "UnityEditor") return false;
            return name is not ("__arglist" or "__makeref" or "__reftype" or "__refvalue" or "abstract" or "as" or "base" or "bool" or "break" or "byte" or "case" or "catch" or "char" or "checked" or "class" or "const" or "continue" or "decimal" or "default" or "delegate" or "do" or "double" or "else" or "enum" or "event" or "explicit" or "extern" or "false" or "finally" or "fixed" or "float" or "for" or "foreach" or "goto" or "if" or "implicit" or "in" or "int" or "interface" or "internal" or "is" or "lock" or "long" or "namespace" or "new" or "null" or "object" or "operator" or "out" or "override" or "params" or "private" or "protected" or "public" or "readonly" or "ref" or "return" or "sbyte" or "sealed" or "short" or "sizeof" or "stackalloc" or "static" or "string" or "struct" or "switch" or "this" or "throw" or "true" or "try" or "typeof" or "uint" or "ulong" or "unchecked" or "unsafe" or "ushort" or "using" or "virtual" or "void" or "volatile" or "while");
        }
        internal static bool IsBuiltIn(BootProfileSettings profile) => profile.id == BootProfileId.DefaultGuid;

        internal static string NextName(IEnumerable<BootProfileSettings> profiles, string prefix) {
            var names = new HashSet<string>(profiles.Select(profile => profile.name), StringComparer.Ordinal);
            if (!names.Contains(prefix)) return prefix;
            for (var suffix = 2; ; suffix++) if (!names.Contains(prefix + suffix)) return prefix + suffix;
        }

        internal static BootProfileSettings Duplicate(BootProfileSettings source, IEnumerable<BootProfileSettings> profiles) {
            return new BootProfileSettings {
                name = NextName(profiles, (source.name ?? "Profile").TrimStart('@') + "Copy"),
                steps = source.steps.Select(step => new BootProfileStep { id = step.id, settings = step.settings.Copy() }).ToList()
            };
        }

        internal static void Rename(BootProfileSettings profile, string name) {
            if (IsBuiltIn(profile)) throw new InvalidOperationException("The built-in Default profile cannot be renamed.");
            profile.name = name;
        }

        internal static void Remove(List<BootProfileSettings> profiles, BootProfileSettings profile) {
            if (IsBuiltIn(profile)) throw new InvalidOperationException("The built-in Default profile cannot be removed.");
            profiles.Remove(profile);
        }

        internal static void Move<T>(List<T> values, int from, int to) {
            if ((uint)from >= values.Count || (uint)to >= values.Count) throw new ArgumentOutOfRangeException();
            if (from == to) return;
            var value = values[from];
            values.RemoveAt(from);
            values.Insert(to, value);
        }
    }
}