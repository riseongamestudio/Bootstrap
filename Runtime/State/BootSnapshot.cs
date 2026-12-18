using System;
using System.Collections.Generic;

namespace RiseOn.Bootstrap {
    public sealed class BootStepSnapshot {
        public string Id { get; internal set; }
        public string Name { get; internal set; }
        public string Owner { get; internal set; }
        public bool Enabled { get; internal set; }
        public bool Background { get; internal set; }
        public BootState State { get; internal set; }
        public BootResult Result { get; internal set; }
        public string Stage { get; internal set; }
        public IReadOnlyList<string> Text { get; internal set; }
        public string WaitingText { get; internal set; }
        public float? Fraction { get; internal set; }
        public float Target { get; internal set; }
        public int Attempt { get; internal set; }
        public double WallSeconds { get; internal set; }
        public double ActiveSeconds { get; internal set; }
        public double QueueSeconds { get; internal set; }
        public double UserSeconds { get; internal set; }
        public bool Slow { get; internal set; }
        public string RootError { get; internal set; }
    }
    public sealed class BootSnapshot {
        public BootProfileId Profile { get; internal set; }
        public long Session { get; internal set; }
        public long Version { get; internal set; }
        public BootRunState State { get; internal set; }
        public IReadOnlyList<BootStepSnapshot> Steps { get; internal set; } = Array.Empty<BootStepSnapshot>();
        public float Target { get; internal set; }
        public bool Indeterminate { get; internal set; }
        public bool Paused { get; internal set; }
        public double ActiveSeconds { get; internal set; }
        public BootDecisionRequest Decision { get; internal set; }
        public IReadOnlyList<string> Errors { get; internal set; } = Array.Empty<string>();
    }
    public sealed class BootAttemptReport {
        public bool HasStarted { get; internal set; }
        public string Name { get; internal set; }
        public string RootError { get; internal set; }
        public string Step { get; internal set; }
        public string ExecutionSource { get; internal set; }
        public int Attempt { get; internal set; }
        public bool Background { get; internal set; }
        public double Started { get; internal set; }
        public double Ended { get; internal set; }
        public double WallSeconds { get; internal set; }
        public double ActiveSeconds { get; internal set; }
        public double QueueSeconds { get; internal set; }
        public double UserSeconds { get; internal set; }
        public BootResult Result { get; internal set; }
    }
    public sealed class BootReport {
        public BootProfileId Profile { get; internal set; }
        public double ElapsedSeconds { get; internal set; }
        public long Session { get; internal set; }
        public string Source { get; internal set; }
        public bool Completed { get; internal set; }
        public IReadOnlyList<BootAttemptReport> Attempts { get; internal set; } = Array.Empty<BootAttemptReport>();
        public IReadOnlyList<string> Errors { get; internal set; } = Array.Empty<string>();
    }
}