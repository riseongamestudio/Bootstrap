using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace RiseOn.Bootstrap {
    public static class ShaderSdk {
        public static WarmupStep Boot { get; } = new();
        public enum Stage { Warmup }
        public class WarmupStep : BootStep {
            public override BootStepSettings CreateDefaults() { var value = BootSettings.Stage("Warmup", "Preparing shaders"); value.Enabled = false; return value; }
            public override string Name => "Warmup shaders";
            public override string Lane => "HeavyLocal";
            public override void Declare(BootDeclaration declaration) { declaration.Stages<Stage>(); }
            public override IEnumerable<string> Validate() {
                if (BootSettings.Current.shaders.Count is 0) yield return "Choose at least one shader variant collection.";
                if (BootSettings.Current.shaders.Exists(x => x == null)) yield return "A shader variant collection is missing.";
            }
            public override async UniTask<BootResult> ExecuteAsync(BootContext context, CancellationToken token) {
                context.Begin(Stage.Warmup);
                var collections = BootSettings.Session.shaders.ToArray();
                for (var i = 0; i < collections.Length; i++) {
                    token.ThrowIfCancellationRequested(); collections[i].WarmUp(); context.Progress((i + 1f) / collections.Length); await context.NextFrameAsync(token);
                }
                return BootResult.Succeeded();
            }
        }
    }
}