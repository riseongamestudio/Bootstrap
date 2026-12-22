using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace RiseOn.Bootstrap {
    internal sealed class NativeBootWindow : IBootDecisionWindow {
        internal static Func<BootDecisionRequest, CancellationToken, UniTask<BootAction>> show;
        public UniTask<BootAction> ShowAsync(BootDecisionRequest request, CancellationToken token) {
            return show != null ? show(request, token) : throw new PlatformNotSupportedException("Bootstrap Native decisions support Android, iOS, and Editor simulation.");
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void Install() { BootCatalog.RegisterNative(() => new NativeBootWindow()); }
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void Editor() { Install(); show = BootEditorOverlay.Show; }
#endif
    }
}