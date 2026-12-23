using System;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace RiseOn.Bootstrap {
    internal sealed class PrefabBootWindow : IBootDecisionWindow, IDisposable {
        private readonly BootDecisionView prefab;
        private readonly int sortingOrder;
        private readonly CancellationTokenSource lifetime = new();
        internal PrefabBootWindow(BootDecisionView prefab, int sortingOrder) { this.prefab = prefab; this.sortingOrder = sortingOrder; }
        public async UniTask<BootAction> ShowAsync(BootDecisionRequest request, CancellationToken token) {
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
            cancel.Token.ThrowIfCancellationRequested();
            var host = new GameObject("Bootstrap Decision View");
            host.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(host);
            PanelSettings panel = null;
            try {
                var view = UnityEngine.Object.Instantiate(prefab, host.transform);
                var document = view.Document;
                // A view without a layout decides in code and shows nothing of its own.
                if (document.panelSettings == null && document.visualTreeAsset != null) throw new InvalidOperationException("Custom Decision View requires PanelSettings.");
                if (document.panelSettings != null) {
                    panel = UnityEngine.Object.Instantiate(document.panelSettings);
                    panel.sortingOrder = sortingOrder;
                    document.panelSettings = panel;
                }
                host.SetActive(true);
                var pending = view.ShowAsync(request, cancel.Token).AsTask();
                var canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using var registration = cancel.Token.Register(() => canceled.TrySetResult(true));
                if (await Task.WhenAny(pending, canceled.Task) != pending) {
                    // AsTask reports a canceled UniTask as faulted. A closed view is not an error.
                    _ = pending.ContinueWith(task => { if (task.Exception.InnerException is not OperationCanceledException) Debug.LogException(task.Exception); }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                    cancel.Token.ThrowIfCancellationRequested();
                }
                cancel.Token.ThrowIfCancellationRequested();
                return await pending;
            } finally {
                // Detach immediately so an obsolete revision cannot keep receiving input.
                host.SetActive(false);
                UnityEngine.Object.Destroy(host);
                if (panel != null) UnityEngine.Object.Destroy(panel);
            }
        }
        public void Dispose() { lifetime.Cancel(); lifetime.Dispose(); }
    }
}