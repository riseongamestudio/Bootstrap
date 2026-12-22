using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using LitMotion;
using UnityEngine;
using UnityEngine.UI;

namespace RiseOn.Bootstrap {
    [RequireComponent(typeof(CanvasGroup))]
    public class BootLoadingView : MonoBehaviour {
        [SerializeField] protected Image progress;
        [SerializeField] protected Text stage;
        [SerializeField] protected Text percent;
        [SerializeField] protected CanvasGroup group;
        [SerializeField] protected float textInterval = 3;
        private long version = -1;
        private float visual, velocity;
        private double rotated;
        private int textIndex, attempt;
        private string stageKey;
        private MotionHandle fade;
        public float Visual => visual;
        internal static async UniTask ExitAllAsync(BootContext context, CancellationToken token) {
            foreach (var view in FindObjectsByType<BootLoadingView>()) await view.ExitAsync(context, token);
        }
        protected virtual void Awake() {
            // A parent Canvas is the game's, and so is its order.
            if (TryGetComponent(out Canvas canvas)) canvas.sortingOrder = BootSettings.Session.loadingSortingOrder;
        }
        protected virtual void Reset() { SetupEditor(); }
        [ContextMenu("Setup Editor")]
        protected virtual void SetupEditor() {
            group = GetComponent<CanvasGroup>();
            var labels = GetComponentsInChildren<Text>(true);
            stage = labels.FirstOrDefault(x => x.name is "Stage");
            percent = labels.FirstOrDefault(x => x.name is "Percent");
            progress = GetComponentsInChildren<Image>(true).FirstOrDefault(x => x.type is Image.Type.Filled);
        }
        protected virtual void Update() { Render(BootstrapSdk.Snapshot, Time.unscaledDeltaTime); }
        protected virtual void OnDestroy() { if (fade.IsActive()) fade.Cancel(); }
        protected virtual void Render(BootSnapshot snapshot, float delta) {
            if (snapshot == null) return;
            visual = Mathf.Min(visual, snapshot.Target);
            if (!snapshot.Paused) visual = Mathf.Min(snapshot.Target, Mathf.SmoothDamp(visual, snapshot.Target, ref velocity, .2f, float.PositiveInfinity, delta));
            if (progress != null && progress.fillAmount != visual) progress.fillAmount = visual;
            var selected = snapshot.Steps.FirstOrDefault(x => x.State is BootState.WaitingForRecovery or BootState.WaitingForPlayer)
                ?? snapshot.Steps.FirstOrDefault(x => x.Enabled && !x.Background && x.State is BootState.Running)
                ?? snapshot.Steps.FirstOrDefault(x => x.Enabled && !x.Background && x.Result == null);
            var key = selected?.Id + ":" + selected?.Stage;
            if (stageKey != key || attempt != selected?.Attempt) { stageKey = key; attempt = selected?.Attempt ?? 0; textIndex = 0; rotated = snapshot.ActiveSeconds; velocity = 0; }
            var waiting = snapshot.Steps.Any(x => x.State is BootState.WaitingForPlayer) || snapshot.Decision != null;
            var rotate = !waiting && !snapshot.Paused && selected?.Text.Count > 1 && snapshot.ActiveSeconds - rotated >= textInterval;
            if (rotate) { textIndex = (textIndex + 1) % selected.Text.Count; rotated = snapshot.ActiveSeconds; }
            var value = snapshot.Indeterminate ? "" : Mathf.FloorToInt(visual * 100) + "%";
            if (percent != null && percent.text != value) percent.text = value;
            if (snapshot.Version == version && !rotate) return;
            version = snapshot.Version;
            var text = snapshot.Decision?.Message ?? (waiting ? selected?.WaitingText : selected?.Result?.Failure?.Message ?? (selected?.Text.Count > 0 ? selected.Text[textIndex % selected.Text.Count] : selected?.Name ?? "Ready"));
            if (stage != null && stage.text != text) stage.text = text;
        }
        protected virtual async UniTask ExitAsync(BootContext context, CancellationToken token) {
            if (group == null) group = GetComponent<CanvasGroup>();
            fade = LMotion.Create(group.alpha, 0, .2f).WithScheduler(MotionScheduler.UpdateIgnoreTimeScale).Bind(value => { if (group != null) group.alpha = value; });
            try { while (fade.IsActive()) { token.ThrowIfCancellationRequested(); await context.NextFrameAsync(token); } }
            finally { if (fade.IsActive()) fade.Cancel(); }
            if (group != null) group.blocksRaycasts = false;
        }
    }
}