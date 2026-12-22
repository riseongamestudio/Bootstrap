using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using AOT;
using UnityEngine;
using UnityEngine.Scripting;

[assembly: AlwaysLinkAssembly]
namespace RiseOn.Bootstrap {
    internal static class NativeIOS {
        private delegate void Picked(long id, int index);
        private static readonly Dictionary<long, (BootDecisionRequest Request, TaskCompletionSource<BootAction> Ready)> pending = new();
        private static readonly Picked callback = Complete;
        private static long serial;
        [DllImport("__Internal")] private static extern void RiseOnBootShow(long id, string title, string message, string first, string second, string third, int count, Picked callback);
        [DllImport("__Internal")] private static extern void RiseOnBootDismiss(long id);
        [DllImport("__Internal")] private static extern int RiseOnBootIsDark();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void Install() {
            if (Application.platform is not RuntimePlatform.IPhonePlayer) return;
            NativeBootWindow.show = Show;
            BootAppearance.readDark = () => RiseOnBootIsDark() != 0;
        }
        private static UniTask<BootAction> Show(BootDecisionRequest request, CancellationToken token) {
            var id = ++serial;
            var ready = new TaskCompletionSource<BootAction>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (pending) pending.Add(id, (request, ready));
            var labels = request.Choices.Select(x => x.Label).ToArray();
            try { RiseOnBootShow(id, request.Title, request.Message, labels.ElementAtOrDefault(0), labels.ElementAtOrDefault(1), labels.ElementAtOrDefault(2), labels.Length, callback); }
            catch { lock (pending) pending.Remove(id); throw; }
            var registration = token.Register(() => { RiseOnBootDismiss(id); lock (pending) pending.Remove(id); ready.TrySetCanceled(); });
            _ = ready.Task.ContinueWith(_ => registration.Dispose());
            return ready.Task.AsUniTask();
        }
        [Preserve, MonoPInvokeCallback(typeof(Picked))]
        private static void Complete(long id, int index) {
            lock (pending) {
                if (!pending.TryGetValue(id, out var entry)) return;
                pending.Remove(id);
                if (index >= 0 && index < entry.Request.Choices.Count) entry.Ready.TrySetResult(entry.Request.Choices[index].Action);
                else entry.Ready.TrySetException(new InvalidOperationException("iOS UIAlertController could not be presented."));
            }
        }
    }
}