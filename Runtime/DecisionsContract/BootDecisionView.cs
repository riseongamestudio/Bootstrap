using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace RiseOn.Bootstrap {
    [RequireComponent(typeof(UIDocument))]
    public abstract class BootDecisionView : MonoBehaviour, IBootDecisionWindow {
        public UIDocument Document => GetComponent<UIDocument>();
        public bool IsDark => ReadTheme() ?? throw new System.InvalidOperationException("This view owns its appearance. Override ReadTheme to expose a light/dark theme.");
        /// <summary>Return null to preserve authored styling; otherwise return the current light/dark preference.</summary>
        protected virtual bool? ReadTheme() { return BootAppearance.Read(); }
        private bool? dark;
        /// <summary>Returns one of the request's choices. It may answer from the failure alone, without showing anything.</summary>
        public abstract UniTask<BootAction> ShowAsync(BootDecisionRequest request, CancellationToken token);
        /// <summary>Asks with the platform's own dialog, for requests this view does not present itself.</summary>
        protected static async UniTask<BootAction> ShowNativeAsync(BootDecisionRequest request, CancellationToken token) {
            var window = BootCatalog.native?.Invoke() ?? throw new System.InvalidOperationException("Native decision window is unavailable.");
            try { return await window.ShowAsync(request, token); } finally { (window as System.IDisposable)?.Dispose(); }
        }
        protected virtual void Update() {
            if (Document.panelSettings == null) return;
            var value = ReadTheme();
            if (!value.HasValue || dark == value) return;
            dark = value;
            ApplyTheme(value.Value);
        }
        protected virtual void ApplyTheme(bool value) {
            Document.rootVisualElement.EnableInClassList("boot-dark", value);
            Document.rootVisualElement.EnableInClassList("boot-light", !value);
        }
    }
}