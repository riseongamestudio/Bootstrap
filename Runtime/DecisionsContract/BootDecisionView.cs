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
        public abstract UniTask<BootAction> ShowAsync(BootDecisionRequest request, CancellationToken token);
        protected virtual void Update() {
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