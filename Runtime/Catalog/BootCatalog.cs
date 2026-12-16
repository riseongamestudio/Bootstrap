using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace RiseOn.Bootstrap {
    internal sealed class BootStageDefinition {
        internal readonly Type type;
        internal readonly long value;
        internal string Key { get; }
        internal BootStageDefinition(Type type, long value, string key) { this.type = type; this.value = value; Key = key; }
    }

    /// <summary>Registration emitted by the Bootstrap generator. Application code uses SDK step objects.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class BootCatalog {
        internal sealed class Entry {
            internal string id;
            internal Func<BootStep> factory;
        }
        internal static readonly Dictionary<string, Entry> editor = new();
        internal static readonly Dictionary<string, Entry> runtime = new();
        internal static readonly Dictionary<Type, BootStageDefinition[]> stageTypes = new();
        internal static readonly List<string> errors = new();
        internal static Func<IBootDecisionWindow> native;

        public static void Register(string id, Func<BootStep> factory, bool editorCatalog) {
            var target = editorCatalog ? editor : runtime;
            if (target.ContainsKey(id)) { errors.Add($"Duplicate step registration: {id}"); return; }
            target.Add(id, new Entry { id = id, factory = factory });
        }
        internal static void RegisterNative(Func<IBootDecisionWindow> factory) { native = factory; }
        public static void RegisterStages<T>(T[] values, string[] names) where T : struct, Enum {
            if (values.Length != names.Length) throw new ArgumentException("Invalid generated stage metadata.");
            var stages = new BootStageDefinition[values.Length];
            for (var i = 0; i < stages.Length; i++) stages[i] = new(typeof(T), Convert.ToInt64(values[i]), names[i]);
            stageTypes[typeof(T)] = stages;
        }
        internal static void Reset() {
            BootStep.ResetInstances();
            runtime.Clear(); errors.Clear();
        }
    }
}