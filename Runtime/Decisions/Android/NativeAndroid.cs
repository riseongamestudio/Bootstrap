using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Scripting;

[assembly: AlwaysLinkAssembly]
namespace RiseOn.Bootstrap {
    internal static class NativeAndroid {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void Install() {
            if (Application.platform is not RuntimePlatform.Android) return;
            NativeBootWindow.show = Show;
            BootAppearance.readDark = () => {
                using var bridge = new AndroidJavaClass("com.riseon.bootstrap.Decision");
                using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                return bridge.CallStatic<bool>("isDark", activity);
            };
        }
        private static UniTask<BootAction> Show(BootDecisionRequest request, CancellationToken token) {
            var callback = new Callback(request);
            using var bridge = new AndroidJavaClass("com.riseon.bootstrap.Decision");
            using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
            bridge.CallStatic("show", activity, request.Title, request.Message, request.Choices.Select(x => x.Label).ToArray(), callback);
            var registration = token.Register(() => {
                using var native = new AndroidJavaClass("com.riseon.bootstrap.Decision");
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var currentActivity = player.GetStatic<AndroidJavaObject>("currentActivity");
                native.CallStatic("dismiss", currentActivity, callback);
                callback.ready.TrySetCanceled();
            });
            _ = callback.ready.Task.ContinueWith(_ => registration.Dispose());
            return callback.ready.Task.AsUniTask();
        }
        [Preserve]
        private sealed class Callback : AndroidJavaProxy {
            internal readonly TaskCompletionSource<BootAction> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly BootDecisionRequest request;
            internal Callback(BootDecisionRequest request) : base("com.riseon.bootstrap.Decision$Callback") { this.request = request; }
            [Preserve] public void picked(int index) {
                if (index >= 0 && index < request.Choices.Count) ready.TrySetResult(request.Choices[index].Action);
                else ready.TrySetException(new InvalidOperationException("Android dialog returned an invalid choice."));
            }
            [Preserve] public void failed() { ready.TrySetException(new InvalidOperationException("Android AlertDialog could not be presented.")); }
        }
    }
}