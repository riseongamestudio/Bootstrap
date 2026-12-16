using System.Threading.Tasks;

namespace RiseOn.Bootstrap {
    public sealed class BootRun {
        private readonly BootSession session;
        public BootProfileId Profile { get; }
        public Task Completed => session.Completed;
        public BootSnapshot Snapshot => session.Snapshot;
        public BootReport Report => session.Report;
        internal BootRun(BootProfileId profile, BootSession session) { Profile = profile; this.session = session; }
    }
}