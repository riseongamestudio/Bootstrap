using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace RiseOn.Bootstrap {
    public static class AddressablesSdk {
        public static InitializeStep Boot { get; } = new();
        public enum Stage { Initialize }
        public class InitializeStep : BootStep {
            public override BootStepSettings CreateDefaults() {
                var settings = BootSettings.Stage("Initialize", "Preparing content");
                // Without it the game cannot load its content.
                settings.Options = new BootFailureOptions { OnFailure = BootFailureAction.AskPlayer };
                return settings;
            }
            public override bool CanRetry => true;
            public override string Name => "Initialize Addressables";
            public override void Declare(BootDeclaration declaration) { declaration.Stages<Stage>(); }
            public override async UniTask<BootResult> ExecuteAsync(BootContext context, CancellationToken token) {
                context.Begin(Stage.Initialize);
                // Addressables is only installed: there is no content to prepare, and initializing it would fail.
                if (!HasSettings()) return BootResult.NotApplicable("This project has no Addressables settings. Create them in Window > Asset Management > Addressables > Groups.", postcondition: true);
                var handle = Addressables.InitializeAsync(false);
                try {
                    while (!handle.IsDone) { token.ThrowIfCancellationRequested(); context.Progress(handle.PercentComplete); await context.NextFrameAsync(token); }
                    if (handle.Status is not AsyncOperationStatus.Succeeded) throw handle.OperationException ?? new InvalidOperationException("Addressables initialization failed.");
                    return BootResult.Succeeded();
                } finally {
                    if (handle.IsValid()) {
                        if (handle.IsDone) Addressables.Release(handle);
                        else handle.Completed += finished => Addressables.Release(finished);
                    }
                }
            }
            private static bool HasSettings() {
#if UNITY_EDITOR
                if (!UnityEditor.EditorBuildSettings.TryGetConfigObject("com.unity.addressableassets", out UnityEngine.Object _)) return false;
#endif
                return BootSceneProfileMap.HasAddressables;
            }
        }
    }
}