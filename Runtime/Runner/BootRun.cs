using System.Threading;
using Cysharp.Threading.Tasks;

namespace RiseOn.Bootstrap {
    public sealed class BootRun {
        private readonly BootSession session;
        public BootProfileId Profile { get; }
        public bool IsReady => session.Completed.IsCompletedSuccessfully;
        public BootSnapshot Snapshot => session.Snapshot;
        public BootReport Report => session.Report;
        internal BootRun(BootProfileId profile, BootSession session) { Profile = profile; this.session = session; }
        /// <summary>Waits until every blocking step finished. Throws when the profile is invalid and cancels when the app session ends.</summary>
        public UniTask WhenReady(CancellationToken token = default) {
            if (token.IsCancellationRequested) return UniTask.FromCanceled(token);
            if (IsReady) return UniTask.CompletedTask;
            var wait = session.Completed.AsUniTask();
            return token.CanBeCanceled ? wait.AttachExternalCancellation(token) : wait;
        }
    }
}