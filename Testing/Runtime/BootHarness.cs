using System;
using System.Linq;
using System.Threading.Tasks;

namespace RiseOn.Bootstrap.Testing {
    public sealed class BootHarness : IDisposable {
        private readonly BootSession session;
        private double time;
        public BootSnapshot Snapshot => session.Snapshot;
        public BootReport Report => session.Report;
        public Task Completed => session.Completed;
        public BootHarness(IBootDecisionWindow window, params BootStep[] steps) : this(window, null, steps) { }
        public BootHarness(IBootDecisionWindow window, BootStepSettings[] schedules, params BootStep[] steps) {
            if (schedules != null && schedules.Length != steps.Length) throw new ArgumentException("Supply one schedule per step.");
            var profile = new BootProfileSettings();
            if (schedules != null) for (var i = 0; i < steps.Length; i++) profile.steps.Add(new() { id = steps[i].GetType().FullName, settings = schedules[i] });
            var plan = new BootPlan(steps.Select(x => (x.GetType().FullName, x)), profile);
            session = new BootSession(1, plan, window, () => window, () => time);
        }
        public void Start() { session.Start(); }
        public void Tick(double seconds = .016) { time += seconds; session.Tick(); }
        public void Pause(bool value) { session.Paused = value; }
        public bool Answer(BootDecisionRequest request, BootAction action) { return session.Answer(request, action); }
        /// <summary>What <see cref="BootStep.RetryAsync"/> does in the app.</summary>
        public void Retry(BootStep step) { session.Retry(step); }
        public void Dispose() { session.Dispose(); }
    }
}