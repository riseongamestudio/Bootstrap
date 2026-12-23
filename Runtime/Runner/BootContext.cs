using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace RiseOn.Bootstrap {
    public sealed class BootContext {
        private readonly BootSession session;
        private readonly BootSession.Attempt attempt;
        private readonly CancellationToken lifetime;
        internal BootContext(BootSession session, BootSession.Attempt attempt, CancellationToken lifetime) { this.session = session; this.attempt = attempt; this.lifetime = lifetime; }
        public long Session => session.Id;
        /// <summary>1 for the first run of the step, then one more for each retry.</summary>
        public int Attempt => attempt.number;
        /// <summary>Whether running the step again can help: the step supports it, and its failure is not final.</summary>
        public bool CanRetry => attempt.node.step.CanRetry && attempt.failure?.CanRetry is not false;
        /// <summary>The settings this step's pack added to it, with the values of the active profile.</summary>
        public T Options<T>() where T : BootStepOptions => (T)attempt.node.settings.Options;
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
        public UniTask NextFrameAsync(CancellationToken token = default) { return session.NextFrame(attempt, lifetime, token); }
        /// <summary>Marks that the player has to answer something, such as a popup. The step's time limit does not count until the result is disposed.</summary>
        public IDisposable WaitForPlayer() => session.WaitForPlayer(attempt);
    }
}