using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RiseOn.Bootstrap {
    [Serializable]
    public sealed class BootStageSettings {
        [SerializeField] private string key;
        [SerializeField] private float weight = 1;
        [SerializeField] private List<string> text = new();
        public string Key { get => key; set => key = value; }
        public float Weight { get => weight; set => weight = value; }
        public List<string> Text => text;
        public BootStageSettings(string key, params string[] text) { this.key = key; this.text.AddRange(text); }
        internal BootStageSettings Copy() { return new(key, text.ToArray()) { weight = weight }; }
    }

    [Serializable]
    public sealed class BootStepSettings {
        [SerializeField] private bool enabled = true;
        [SerializeField] private bool background;
        [SerializeField] private float weight = 1;
        [SerializeField] private float slowSeconds = 10;
        [SerializeField] private bool showBackgroundErrors = true;
        [SerializeField] private List<string> after = new();
        [SerializeField] private List<BootStageSettings> stages = new();
        [SerializeField] private List<BootAction> actions = new() { BootAction.Retry };
        [SerializeField] private string retryText = "Retry";
        [SerializeField] private string continueText = "Continue";
        [SerializeField] private string skipText = "Skip";
        [SerializeField] private string failureTitle = "Startup failed";
        [SerializeField] private string failureMessage = "We couldn't finish starting the game.";
        [SerializeField] private string waitingText = "Waiting for your response";
        public bool Enabled { get => enabled; set => enabled = value; }
        public bool Background { get => background; set => background = value; }
        public float Weight { get => weight; set => weight = value; }
        public float SlowSeconds { get => slowSeconds; set => slowSeconds = value; }
        public bool ShowBackgroundErrors { get => showBackgroundErrors; set => showBackgroundErrors = value; }
        internal List<string> After => after;
        public List<BootStageSettings> Stages => stages;
        public List<BootAction> Actions => actions;
        public string RetryText { get => retryText; set => retryText = value; }
        public string ContinueText { get => continueText; set => continueText = value; }
        public string SkipText { get => skipText; set => skipText = value; }
        public string FailureTitle { get => failureTitle; set => failureTitle = value; }
        public string FailureMessage { get => failureMessage; set => failureMessage = value; }
        public string WaitingText { get => waitingText; set => waitingText = value; }
        internal string Label(BootAction action) { return action switch { BootAction.Retry => retryText, BootAction.Continue => continueText, BootAction.Skip => skipText, _ => "" }; }
        internal BootStepSettings Copy() {
            var copy = new BootStepSettings { enabled = enabled, background = background, weight = weight, slowSeconds = slowSeconds, showBackgroundErrors = showBackgroundErrors, retryText = retryText, continueText = continueText, skipText = skipText };
            copy.after = new(after); copy.stages = stages.Select(x => x.Copy()).ToList(); copy.actions = new(actions);
            copy.failureTitle = failureTitle; copy.failureMessage = failureMessage; copy.waitingText = waitingText;
            return copy;
        }
    }

    internal sealed class BootSettings : ScriptableObject {
        internal const string ResourcePath = "RiseOnBootstrapperSettings";
        private static BootSettings current;
        private static BootSettings frozen;
        private static Dictionary<int, string> playerScenes;
        internal static void InstallSceneProfiles(int[] indices, string[] profiles) {
            if (indices.Length != profiles.Length) throw new InvalidOperationException("Invalid built boot scene profile mapping.");
            var mapping = new Dictionary<int, string>();
            for (var i = 0; i < indices.Length; i++) mapping.Add(indices[i], profiles[i]);
            if (playerScenes != null) {
                if (playerScenes.Count != mapping.Count || playerScenes.Any(entry => !mapping.TryGetValue(entry.Key, out var profile) || profile != entry.Value))
                    throw new InvalidOperationException("The boot scene profile mapping changed during the app session.");
                return;
            }
            playerScenes = mapping;
        }
        [SerializeField] internal BootDecisionView decisionViewPrefab;
        [SerializeField] internal int decisionSortingOrder = 32760;
        [SerializeField] internal int loadingSortingOrder = 10000;
        [SerializeField] internal bool autoStart = true;
        [SerializeField] internal string defaultProfile = BootProfileId.DefaultGuid;
        [SerializeField] internal List<BootProfileSettings> profiles = new() { BootProfileSettings.Default() };
        [SerializeField] internal List<BootSceneProfile> scenes = new();
        internal BootProfileSettings Profile(BootProfileId id) {
            return profiles.SingleOrDefault(x => x.id == id.Guid) ?? throw new InvalidOperationException("Unknown boot profile " + id + ". Apply profile keys in Project Settings > RiseOn > Bootstrap.");
        }
        internal BootProfileId ResolveScene(int index, string guid = null) {
            if (guid != null) return new BootProfileId(scenes.SingleOrDefault(x => x.sceneGuid == guid)?.profile ?? defaultProfile);
            if (playerScenes == null) throw new InvalidOperationException("The build is missing its boot scene profile mapping. Build with the Bootstrap build processor enabled.");
            return new BootProfileId(playerScenes.TryGetValue(index, out var profile) ? profile : defaultProfile);
        }
        [SerializeField] internal List<ShaderVariantCollection> shaders = new();
        internal static BootSettings Current {
            get {
                if (current != null) return current;
                current = Resources.Load<BootSettings>(ResourcePath);
                if (current == null) { current = CreateInstance<BootSettings>(); current.hideFlags = HideFlags.DontSave; }
                return current;
            }
        }
        internal static BootSettings Session => frozen != null ? frozen : Current;
        internal static void Clear() {
            if (frozen != null) Release(frozen);
            frozen = null; playerScenes = null;
            if (current != null && (current.hideFlags & HideFlags.DontSave) is not 0) Release(current);
            current = null;
        }
        private static void Release(BootSettings settings) { if (Application.isPlaying) Destroy(settings); else DestroyImmediate(settings); }
        internal static void Freeze() {
            frozen = Instantiate(Current); frozen.name = ResourcePath; frozen.hideFlags = HideFlags.DontSave;
        }
        internal static BootStepSettings Stage(string key, string text) {
            var settings = new BootStepSettings(); settings.Stages.Add(new(key, text)); return settings;
        }

    }
}