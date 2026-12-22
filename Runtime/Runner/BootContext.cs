using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace RiseOn.Bootstrap {
    public sealed class BootContext {
        private readonly BootSession session;
        private readonly BootSession.Attempt attempt;
        internal BootContext(BootSession session, BootSession.Attempt attempt) { this.session = session; this.attempt = attempt; }
        public long Session => session.Id;
        public int Attempt => attempt.number;
        public double ActiveSeconds => session.ActiveSeconds;
        public void Begin<T>(T stage) where T : struct, Enum {
            var value = Convert.ToInt64(stage);
            session.Post(attempt, () => session.Begin(attempt, typeof(T), value));
        }
        public void Progress(float fraction) {
            if (float.IsNaN(fraction) || float.IsInfinity(fraction) || fraction < 0 || fraction > 1)
                throw new ArgumentOutOfRangeException(nameof(fraction), "Progress must be finite and in [0, 1].");
            session.Post(attempt, () => session.Progress(attempt, fraction));
        }
        public void Indeterminate() { session.Post(attempt, () => session.Progress(attempt, null)); }
        public UniTask NextFrameAsync(CancellationToken token = default) { return session.NextFrame(attempt, token); }
        /// <summary>Serializes an SDK modal with Boot decisions. Dispose only after the native SDK reports dismissal.</summary>
        public UniTask<IDisposable> WaitForPlayerAsync(CancellationToken token = default) { return session.WaitForPlayer(attempt, token); }
    }
}