using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace RiseOn.Bootstrap {
    internal sealed class BootSession : IDisposable {
        internal sealed class Attempt {
            internal BootNode node;
            internal int number;
            internal BootResult result;
            internal Task<BootResult> task;
            internal readonly CancellationTokenSource cancel = new();
            // The failure its pack is deciding about, and that decision. The decision has its own lifetime: a time limit cancels the work, not the choice.
            internal BootFailure failure;
            internal Task<BootBranch> decision;
            internal readonly CancellationTokenSource deciding = new();
            internal int stage = -1;
            internal float?[] fractions;
            internal double wall, active, queue, user, start, end;
            internal bool settled, timedOut;
            internal int waits;
            internal BootState State => settled ? BootState.Finished : waits > 0 ? BootState.WaitingForPlayer : failure != null ? BootState.HandlingFailure : task != null ? BootState.Running : BootState.Pending;
            internal void Cancel() { cancel.Cancel(); deciding.Cancel(); }
        }
        private sealed class Lease : IDisposable {
            private Action release;
            internal Lease(Action release) { this.release = release; }
            public void Dispose() { Interlocked.Exchange(ref release, null)?.Invoke(); }
        }
        private readonly BootPlan plan;
        private readonly BootProfileId profile;
        private readonly Dictionary<BootNode, Attempt> current = new();
        private readonly List<Attempt> history = new();
        private readonly ConcurrentQueue<Action> posted = new();
        private readonly List<UniTaskCompletionSource> frames = new();
        private readonly CancellationTokenSource cancel = new();
        private readonly TaskCompletionSource<bool> completed;
        private readonly Func<double> clock;
        private readonly Dictionary<string, (int Mode, double Delay)> simulations;
        private List<BootNode> retry;
        private double timeline;
        private bool started, disposed, summarized;
        private double previous;
        private long version;
        private bool paused;
        internal long Id { get; }
        internal double ActiveSeconds { get; private set; }
        internal Task Completed => completed.Task;
        internal BootSnapshot Snapshot { get; private set; }
        internal BootReport Report { get; private set; }
        internal bool Started => started;
        internal bool Paused {
            get => paused;
            set {
                if (paused == value) return;
                paused = value;
                previous = clock();
            }
        }

        internal BootSession(long id, BootPlan plan, Func<double> clock = null, Dictionary<string, (int Mode, double Delay)> simulations = null, TaskCompletionSource<bool> completion = null, BootProfileId profile = default) {
            Id = id; this.profile = profile; this.plan = plan; this.clock = clock ?? (() => Time.realtimeSinceStartupAsDouble); this.simulations = simulations;
            completed = completion ?? new(TaskCreationOptions.RunContinuationsAsynchronously);
            previous = this.clock();
            foreach (var node in plan.nodes) Reset(node, 1);
            Publish();
        }
        internal void Start() {
            if (disposed || started) return;
            if (plan.errors.Count > 0) { completed.TrySetException(new InvalidOperationException("Invalid boot profile: " + string.Join("; ", plan.errors))); return; }
            started = true; Publish();
        }
        internal void Post(Attempt attempt, Action action) {
            posted.Enqueue(() => {
                if (!Current(attempt) || attempt.settled || attempt.failure != null) return;
                try { action(); } catch (Exception exception) { Fail(attempt, exception); }
            });
        }
        internal async UniTask NextFrame(Attempt attempt, CancellationToken lifetime, CancellationToken token) {
            if (disposed || !Current(attempt)) throw new OperationCanceledException();
            var ready = new UniTaskCompletionSource();
            using var ended = lifetime.Register(() => ready.TrySetCanceled());
            using var waiter = token.Register(() => ready.TrySetCanceled());
            posted.Enqueue(() => {
                if (!Current(attempt) || token.IsCancellationRequested || lifetime.IsCancellationRequested) ready.TrySetCanceled();
                else frames.Add(ready);
            });
            await ready.Task;
        }
        internal IDisposable WaitForPlayer(Attempt attempt) {
            attempt.waits++;
            return new Lease(() => posted.Enqueue(() => attempt.waits--));
        }
        internal void Begin(Attempt attempt, Type type, long value) {
            var index = attempt.node.declaration.stages.FindIndex(x => x.type == type && x.value == value);
            if (index < 0 || index < attempt.stage) throw new InvalidOperationException("Stage is undeclared or moves backward within an attempt.");
            for (var i = 0; i < index; i++) attempt.fractions[i] = 1;
            attempt.stage = index;
        }
        internal void Progress(Attempt attempt, float? value) {
            if (attempt.stage < 0) throw new InvalidOperationException("Begin a declared stage before reporting progress.");
            attempt.fractions[attempt.stage] = value;
        }

        internal void Tick() {
            if (disposed) return;
            var now = clock();
            var elapsed = Math.Max(0, now - previous); previous = now;
            var dt = paused ? 0 : elapsed;
            // Nothing works while every unfinished step waits for the player.
            if (started && current.Values.Any(x => !x.settled)) timeline += dt;
            if (started && current.Values.Any(x => !x.settled && x.State is not BootState.WaitingForPlayer)) ActiveSeconds += dt;
            if (!paused) {
                var waiting = frames.ToArray(); frames.Clear();
                foreach (var frame in waiting) frame.TrySetResult();
            }
            while (posted.TryDequeue(out var action)) action();
            if (!started || plan.errors.Count > 0) { Publish(); return; }
            foreach (var attempt in current.Values.ToArray()) {
                if (!attempt.settled) {
                    attempt.wall += dt;
                    var state = attempt.State;
                    if (state is BootState.WaitingForPlayer) attempt.user += dt;
                    else if (state is BootState.Running) attempt.active += dt;
                    else attempt.queue += dt;
                }
                if (attempt.decision is { IsCompleted: true }) Decide(attempt);
                if (attempt.failure != null || attempt.settled || attempt.task == null) continue;
                if (attempt.task.IsCompleted) { Settle(attempt); continue; }
                var limit = attempt.node.settings.TimeLimit;
                if (limit > 0 && attempt.active >= limit) TimeOut(attempt, limit);
            }
            // A step that ignored its time limit may never end, so its retry does not wait for it.
            if (retry != null && retry.All(x => current[x].task == null || current[x].task.IsCompleted || current[x].timedOut)) {
                foreach (var node in retry) Reset(node, current[node].number + 1);
                retry = null;
            }
            if (!paused && retry == null) {
                foreach (var node in plan.nodes) {
                    var attempt = current[node];
                    if (attempt.task != null || attempt.failure != null || attempt.settled || node.dependencies.Any(x => !current[x].settled)) continue;
                    // The game went on without a step this one needs. Steps that only come later in the order still run.
                    var missing = node.required.Select(x => current[x]).FirstOrDefault(x => !x.result.AllowsDependents);
                    if (missing != null) { Finish(attempt, BootResult.Skipped($"Needs {missing.node.id}, which is unavailable: {missing.result}")); continue; }
                    if (node.step.Lane != null && current.Values.Any(x => x != attempt && x.task != null && !x.task.IsCompleted && x.node.step.Lane == node.step.Lane)) continue;
                    Run(attempt);
                }
            }
            if (!completed.Task.IsCompleted && plan.nodes.Where(x => x.settings.Enabled && !x.settings.Background).All(x => current[x].settled)) {
                completed.TrySetResult(true);
            }
            if (!summarized && completed.Task.IsCompletedSuccessfully) Summarize();
            Publish();
        }

        private void Run(Attempt attempt) {
            attempt.start = timeline;
            var context = new BootContext(this, attempt, attempt.cancel.Token);
            try {
                if (simulations != null && simulations.TryGetValue(attempt.node.id, out var simulation) && simulation.Mode is not 0) {
                    var delay = simulation.Mode is 2 ? Math.Max(simulation.Delay, 2 * attempt.node.settings.SlowSeconds) : 0;
                    attempt.task = Simulate(context, simulation.Mode, delay, attempt.cancel.Token).AsTask();
                } else attempt.task = attempt.node.step.ExecuteAsync(context, attempt.cancel.Token).AsTask();
            } catch (Exception exception) { Fail(attempt, exception); }

            static async UniTask<BootResult> Simulate(BootContext context, int mode, double delay, CancellationToken token) {
                var start = context.ActiveSeconds;
                while (context.ActiveSeconds - start < delay) await context.NextFrameAsync(token);
                if (mode is 1) return BootResult.Failed(new("EditorSimulation", "Injected", "Execute", "Simulated failure", "This step is using the local Editor failure simulation."));
                return BootResult.Succeeded("EditorSimulation");
            }
        }
        private void Settle(Attempt attempt) {
            try {
                if (attempt.task.IsFaulted) { Fail(attempt, attempt.task.Exception.InnerException ?? attempt.task.Exception); return; }
                var result = attempt.task.GetAwaiter().GetResult() ?? throw new InvalidOperationException("Step returned no result.");
                // Only this session may cancel an attempt, so a step that cancels itself, such as an SDK timeout, has failed.
                if (result.Outcome is BootOutcome.Canceled) Fail(attempt, new OperationCanceledException(result.Reason));
                else if (result.Outcome is BootOutcome.Failed) Fail(attempt, result.Failure);
                else Finish(attempt, result);
            } catch (Exception exception) { Fail(attempt, exception); }
        }
        private void TimeOut(Attempt attempt, float limit) {
            attempt.timedOut = true;
            var exception = new TimeoutException($"The step did not finish within its time limit of {limit} seconds.");
            attempt.cancel.Cancel();
            Fail(attempt, new BootFailure("Bootstrap", "TimeLimit", Phase(attempt), attempt.node.step.Name + " took too long", exception.Message, exception: exception));
        }
        private static string Phase(Attempt attempt) => attempt.stage < 0 ? "Execute" : attempt.node.declaration.stages[attempt.stage].Key;
        private void Fail(Attempt attempt, Exception exception) {
            Fail(attempt, new BootFailure("Managed", exception.GetType().FullName, Phase(attempt), attempt.node.step.Name + " failed", string.IsNullOrWhiteSpace(exception.Message) ? exception.GetType().Name : exception.Message, exception: exception));
        }
        // What happens next belongs to the pack that owns the step. Boot only waits for its answer.
        private void Fail(Attempt attempt, BootFailure failure) {
            if (attempt.settled || attempt.failure != null) return;
            attempt.failure = failure;
            Debug.LogError($"Bootstrap {attempt.node.id}, attempt {attempt.number}: {failure.Domain}/{failure.Code}\n{failure.Title}: {failure.Message}" + (failure.Exception == null ? "" : "\n" + failure.Exception));
            try { attempt.decision = attempt.node.step.HandleFailureAsync(failure, new BootContext(this, attempt, attempt.deciding.Token), attempt.deciding.Token).AsTask(); }
            catch (Exception exception) { attempt.decision = Task.FromException<BootBranch>(exception); }
            if (attempt.decision.IsCompleted) Decide(attempt);
        }
        private void Decide(Attempt attempt) {
            var decision = attempt.decision; attempt.decision = null;
            // The step is already running again or boot has ended, so this answer came too late.
            if (attempt.deciding.IsCancellationRequested) { _ = decision.Exception; return; }
            var branch = BootBranch.Continue;
            if (decision.Status is TaskStatus.RanToCompletion) branch = decision.Result;
            else Debug.LogError($"Bootstrap {attempt.node.id}: its failure handler ended without an answer, so the game goes on without the step.\n{decision.Exception?.InnerException}");
            Finish(attempt, branch.result ?? BootResult.Failed(attempt.failure), branch.retry);
            if (branch.retry) Restart(new[] { attempt });
        }
        private void Finish(Attempt attempt, BootResult result, bool again = false) {
            if (attempt.settled) return;
            attempt.result = result; attempt.settled = true; attempt.end = timeline;
            for (var i = 0; !again && i < attempt.fractions.Length; i++) attempt.fractions[i] = 1;
            if (!again) attempt.node.step.SetReady(result);
        }
        private void Reset(BootNode node, int number) {
            node.step.Bind(plan.errors.Count > 0 ? new InvalidOperationException("Invalid boot profile: " + string.Join("; ", plan.errors)) : null);
            var attempt = new Attempt { node = node, number = number, fractions = new float?[node.declaration.stages.Count] };
            current[node] = attempt; history.Add(attempt);
            if (!node.settings.Enabled) Finish(attempt, BootResult.Skipped("Disabled in active profile"));
        }
        private bool Current(Attempt attempt) { return !disposed && current.TryGetValue(attempt.node, out var value) && ReferenceEquals(value, attempt); }

        /// <summary>Runs a failed step again, or the failed steps it waits for, together with the steps that were skipped because of them.</summary>
        internal void Retry(BootStep step) {
            if (disposed) return;
            var needed = new List<BootNode> { plan.nodes.First(x => ReferenceEquals(x.step, step)) };
            for (var i = 0; i < needed.Count; i++) needed.AddRange(needed[i].required.Where(x => !needed.Contains(x)));
            var failed = needed.Select(x => current[x]).Where(x => (x.failure != null && !x.settled || x.result?.Outcome is BootOutcome.Failed) && retry?.Contains(x.node) is not true).ToArray();
            if (failed.Length is 0) return;
            var final = failed.FirstOrDefault(x => !x.node.step.CanRetry);
            if (final != null) throw new InvalidOperationException(final.node.step.Name + ": this step cannot run again in this app session. " + (final.result?.Failure ?? final.failure));
            Restart(failed);
            Publish();
        }
        private void Restart(Attempt[] failed) {
            var affected = failed.SelectMany(x => Descendants(x.node)).ToHashSet();
            // Steps that already ran keep their outcome, and steps still waiting for their turn keep waiting.
            var nodes = plan.nodes.Where(x => failed.Contains(current[x]) || affected.Contains(x) && current[x].settled && current[x].task == null && x.settings.Enabled).ToList();
            foreach (var node in nodes) {
                current[node].Cancel();
                if (node.step.Result != null) node.step.ResetReady();
            }
            retry = retry == null ? nodes : retry.Union(nodes).ToList();
        }
        private IEnumerable<BootNode> Descendants(BootNode root) {
            var found = new HashSet<BootNode> { root };
            bool changed;
            do { changed = false; foreach (var node in plan.nodes) if (node.dependencies.Any(found.Contains)) changed |= found.Add(node); } while (changed);
            return plan.nodes.Where(found.Contains);
        }
        private BootRunState SnapshotState() {
            if (disposed) return BootRunState.Canceled;
            if (plan.errors.Count > 0) return BootRunState.Invalid;
            if (completed.Task.Status is TaskStatus.RanToCompletion) return BootRunState.Completed;
            return started ? BootRunState.Running : BootRunState.Prepared;
        }
        private void Publish() {
            var states = plan.nodes.Select(node => {
                var a = current[node];
                var stage = a.stage < 0 ? null : node.declaration.stages[a.stage].Key;
                var stageSettings = node.settings.Stages.FirstOrDefault(x => x.Key == stage);
                var weights = node.declaration.stages.Select(s => (double)(node.settings.Stages.FirstOrDefault(x => x.Key == s.Key)?.Weight ?? 1)).ToArray();
                var total = weights.Sum();
                var target = total > 0 ? (float)(a.fractions.Select((p, i) => (p ?? 0) * weights[i]).Sum() / total) : 0;
                return new BootStepSnapshot { Id = node.id, Name = node.step.Name, Owner = node.step.Owner, Enabled = node.settings.Enabled, Background = node.settings.Background, State = a.State, Failure = a.settled ? null : a.failure, Result = a.result, Stage = stage, Text = Array.AsReadOnly(stageSettings?.Text.ToArray() ?? Array.Empty<string>()), WaitingText = node.settings.WaitingText, Fraction = a.stage < 0 ? null : a.fractions[a.stage], Target = target, Attempt = a.number, WallSeconds = a.wall, ActiveSeconds = a.active, QueueSeconds = a.queue, UserSeconds = a.user, Slow = !a.settled && a.active >= node.settings.SlowSeconds };
            }).ToArray();
            var blocking = plan.nodes.Where(x => x.settings.Enabled && !x.settings.Background).ToArray();
            var denominator = blocking.Sum(x => (double)x.settings.Weight);
            var progress = denominator > 0 ? (float)(blocking.Sum(x => (double)x.settings.Weight * states[plan.nodes.IndexOf(x)].Target) / denominator) : (completed.Task.IsCompletedSuccessfully ? 1 : 0);
            progress = completed.Task.IsCompletedSuccessfully ? 1 : Math.Min(progress, .999999f);
            var indeterminate = !completed.Task.IsCompletedSuccessfully && blocking.Any(x => !current[x].settled && current[x].fractions.Any(p => !p.HasValue));
            var next = new BootSnapshot { Profile = profile, Session = Id, Version = version + 1, State = SnapshotState(), Steps = Array.AsReadOnly(states), Target = progress, Indeterminate = indeterminate, Paused = paused, ActiveSeconds = ActiveSeconds, Errors = Array.AsReadOnly(plan.errors.ToArray()) };
            if (!Same(Snapshot, next)) { Snapshot = next; version++; }
            Report = new() { Profile = profile, ElapsedSeconds = timeline, Session = Id, Source = Application.isEditor ? "Editor" : "Player", Completed = completed.Task.IsCompletedSuccessfully, Errors = Array.AsReadOnly(plan.errors.ToArray()), Attempts = Array.AsReadOnly(history.Select(a => new BootAttemptReport { Step = a.node.id, HasStarted = a.task != null || a.start > 0 || a.result?.Outcome is BootOutcome.Failed, Name = a.node.step.Name, ExecutionSource = simulations != null && simulations.TryGetValue(a.node.id, out var simulation) && simulation.Mode is not 0 ? "EditorSimulation" : Application.isEditor ? "Editor" : "Player", Attempt = a.number, Background = a.node.settings.Background, Started = a.start, Ended = a.end, WallSeconds = a.wall, ActiveSeconds = a.active, QueueSeconds = a.queue, UserSeconds = a.user, Result = a.result }).ToArray()) };

            static bool Same(BootSnapshot a, BootSnapshot b) {
                if (a == null || a.State != b.State || a.Target != b.Target || a.Indeterminate != b.Indeterminate || a.Paused != b.Paused || a.ActiveSeconds != b.ActiveSeconds || !a.Errors.SequenceEqual(b.Errors)) return false;
                return a.Steps.Zip(b.Steps, (x, y) => x.State == y.State && x.Failure == y.Failure && x.Result == y.Result && x.Stage == y.Stage && x.Fraction == y.Fraction && x.Target == y.Target && x.Attempt == y.Attempt && x.WallSeconds == y.WallSeconds && x.ActiveSeconds == y.ActiveSeconds && x.QueueSeconds == y.QueueSeconds && x.UserSeconds == y.UserSeconds && x.Slow == y.Slow).All(x => x);
            }
        }
        public void Dispose() {
            if (disposed) return;
            disposed = true; cancel.Cancel();
            foreach (var a in current.Values) {
                a.Cancel(); if (!a.settled) a.node.step.SetReady(BootResult.Canceled("Session ended"));
            }
            foreach (var frame in frames) frame.TrySetCanceled();
            frames.Clear();
            completed.TrySetCanceled();
            if (!summarized) Summarize();
            Publish();
        }
        private void Summarize() {
            summarized = true;
            Debug.Log($"Bootstrap session {Id}: {SnapshotState()}, {current.Values.Count(x => x.result?.Valid is true)}/{current.Count} valid outcomes.");
        }
    }
}