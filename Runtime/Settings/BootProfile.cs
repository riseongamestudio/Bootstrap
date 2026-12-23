using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RiseOn.Bootstrap {
    [Serializable]
    public struct BootProfileId : IEquatable<BootProfileId> {
        internal const string DefaultGuid = "00000000000000000000000000000001";
        [SerializeField] private string guid;
        public string Guid => guid;
        public static BootProfileId Default => new(DefaultGuid);
        public BootProfileId(string guid) {
            if (!System.Guid.TryParseExact(guid, "N", out var parsed)) throw new ArgumentException("A boot profile needs a 32-character GUID.", nameof(guid));
            this.guid = parsed.ToString("N");
        }
        public bool Equals(BootProfileId other) { return guid == other.guid; }
        public override bool Equals(object other) { return other is BootProfileId value && Equals(value); }
        public override int GetHashCode() { return guid?.GetHashCode() ?? 0; }
        public override string ToString() { return guid ?? "<empty profile>"; }
        public static bool operator ==(BootProfileId a, BootProfileId b) { return a.Equals(b); }
        public static bool operator !=(BootProfileId a, BootProfileId b) { return !a.Equals(b); }
    }

    [Serializable]
    internal sealed class BootProfileSettings {
        [SerializeField] internal string id = System.Guid.NewGuid().ToString("N");
        [SerializeField] internal string name = "NewProfile";
        [SerializeField] internal List<BootProfileStep> steps = new();
        internal BootStepSettings Resolve(string step, BootStep source) {
            var defaults = source.CreateDefaults();
            if (steps.FirstOrDefault(x => x.id == step)?.settings is not { } settings) return defaults;
            // Saved before the pack gave its step these options.
            if (settings.Options?.GetType() != defaults.Options?.GetType()) settings.Options = defaults.Options;
            return settings;
        }
        internal BootStepSettings Edit(string step, BootStep source) {
            var entry = steps.FirstOrDefault(x => x.id == step);
            if (entry == null) { entry = new() { id = step, settings = source.CreateDefaults().Copy() }; steps.Add(entry); }
            return entry.settings;
        }
        internal static BootProfileSettings Default() { return new() { id = BootProfileId.DefaultGuid, name = "Default" }; }
    }
    [Serializable]
    internal sealed class BootProfileStep {
        [SerializeField] internal string id;
        [SerializeField] internal BootStepSettings settings;
    }
    [Serializable]
    internal sealed class BootSceneProfile {
        [SerializeField] internal string sceneGuid;
        [SerializeField] internal string profile = BootProfileId.DefaultGuid;
    }
}