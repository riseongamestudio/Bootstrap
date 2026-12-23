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
            internal BootState state;
            internal BootResult result;
            internal Task<BootResult> task;
            internal readonly CancellationTokenSource cancel = new();
            internal int stage = -1;
            internal float?[] fractions;
            internal double wall, active, queue, user, start, end;
            internal bool settled;
            internal bool accepted, recovering, timedOut;
            internal double limitFrom;
            internal string root;
            internal bool Done => accepted || settled && result?.Valid is true;
        }
        private sealed class Modal {
            internal Attempt attempt;
            internal CancellationToken token;
            internal UniTaskCompletionSource<IDisposable> ready;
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
        private readonly List<(Attempt Attempt, CancellationToken Token, UniTaskCompletionSource Ready)> frames = new();
        private readonly Queue<Modal> modals = new();
        private readonly CancellationTokenSource cancel = new();
        private readonly TaskCompletionSource<bool> completed;
        private readonly Func<double> clock;
        private readonly IBootDecisionWindow window;
        private readonly Func<IBootDecisionWindow> native;
        private readonly List<string> errors = new();
        private readonly Dictionary<string, (int Mode, double Delay)> simulations;
        private List<BootNode> retry;
        private BootDecisionRequest decision;
        private Task<BootAction> decisionTask;
        private Attempt decisionOwner;
        private Attempt[] decisionMembers = Array.Empty<Attempt>();
        private CancellationTokenSource decisionCancel;
        private IBootDecisionWindow nativeWindow;
        private double timeline;
        private bool fallback;
        private bool modalBusy;
        private bool started, disposed, summarized;
        private double previous;
        private long version, failureSerial;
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

        internal BootSession(long id, BootPlan plan, IBootDecisionWindow window, Func<IBootDecisionWindow> native, Func<double> clock = null, Dictionary<string, (int Mode, double Delay)> simulations = null, TaskCompletionSource<bool> completion = null, BootProfileId profile = default) {
            Id = id; this.profile = profile; this.plan = plan; this.window = window; this.native = native; this.clock = clock ?? (() => Time.realtimeSinceStartupAsDouble); this.simulations = simulations;
            completed = completion ?? new(TaskCreationOptions.RunContinuationsAsynchronously);
            errors.AddRange(plan.errors);
            previous = this.clock();
            foreach (var node in plan.nodes) Reset(node, 1);
            Publish();
        }
        internal void Start() {
            if (disposed || started) return;
            if (errors.Count > 0) { completed.TrySetException(new InvalidOperationException("Invalid boot profile: " + string.Join("; ", errors))); return; }
            started = true; Publish();
        }
        internal void Post(Attempt attempt, Action action) {
            posted.Enqueue(() => {
                if (!Current(attempt) || attempt.settled) return;
                try { action(); } catch (Exception exception) { Fail(attempt, exception); }
            });
        }
        internal async UniTask NextFrame(Attempt attempt, CancellationToken token) {
            if (disposed || !Current(attempt)) throw new OperationCanceledException();
            var ready = new UniTaskCompletionSource();
            using var ended = attempt.cancel.Token.Register(() => ready.TrySetCanceled());
            using var waiter = token.Register(() => ready.TrySetCanceled());
            posted.Enqueue(() => {
                if (!Current(attempt) || token.IsCancellationRequested || attempt.cancel.IsCancellationRequested) ready.TrySetCanceled();
                else frames.Add((attempt, token, ready));
            });
            await ready.Task;
        }
        internal async UniTask<IDisposable> WaitForPlayer(Attempt attempt, CancellationToken token) {
            if (disposed || !Current(attempt)) throw new OperationCanceledException();
            var ready = new UniTaskCompletionSource<IDisposable>();
            using var ended = attempt.cancel.Token.Register(() => ready.TrySetCanceled());
            using var waiter = token.Register(() => ready.TrySetCanceled());
            posted.Enqueue(() => modals.Enqueue(new Modal { attempt = attempt, ready = ready, token = token }));
            return await ready.Task;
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
            if (started && (current.Values.Any(x => !x.settled) || modalBusy)) timeline += dt;
            if (started && !modalBusy && current.Values.Any(x => !x.settled)) ActiveSeconds += dt;
            var waiting = frames.ToArray(); frames.Clear();
            foreach (var frame in waiting) {
                if (!Current(frame.Attempt) || frame.Token.IsCancellationRequested || frame.Attempt.cancel.IsCancellationRequested) frame.Ready.TrySetCanceled();
                else if (paused) frames.Add(frame);
                else frame.Ready.TrySetResult();
            }
            while (posted.TryDequeue(out var action)) action();
            if (!started || errors.Count > 0 && plan.errors.Count > 0) { Publish(); return; }
            foreach (var attempt in current.Values.ToArray()) {
                if (!attempt.settled) {
                    attempt.wall += dt;
                    if (attempt.state is BootState.WaitingForPlayer || ReferenceEquals(decisionOwner, attempt)) attempt.user += dt;
                    else if (attempt.state is BootState.Running && !modalBusy) attempt.active += dt;
                    else attempt.queue += dt;
                }
                if (AwaitsDecision(attempt)) {
                    attempt.wall += dt;
                    if (ReferenceEquals(decisionOwner, attempt)) attempt.user += dt;
                    else attempt.queue += dt;
                }
                if (attempt.task != null && attempt.task.IsCompleted && !attempt.settled) Settle(attempt);
                var limit = attempt.node.settings.TimeLimit;
                if (limit > 0 && attempt.task != null && !attempt.settled && attempt.active - attempt.limitFrom >= limit) TimeOut(attempt, limit);
            }
            // A step that ignored its time limit may never end, so its retry does not wait for it.
            if (retry != null && retry.All(x => current[x].task == null || current[x].task.IsCompleted || current[x].timedOut)) {
                foreach (var node in retry) Reset(node, current[node].number + 1);
                retry = null;
            }
            if (!paused && retry == null) {
                foreach (var node in plan.nodes) {
                    var attempt = current[node];
                    if (!node.settings.Enabled || attempt.task != null || attempt.settled) continue;
                    var blocked = node.dependencies.Select(x => current[x]).FirstOrDefault(x => x.state is BootState.BlockedByDependency || x.settled && !x.Done);
                    if (blocked != null) { attempt.state = BootState.BlockedByDependency; attempt.root = blocked.root ?? blocked.node.id; continue; }
                    // The game went on without a step this one needs. Steps that only come later in the order still run.
                    var missing = node.required.Select(x => current[x]).FirstOrDefault(x => x.Done && !x.result.AllowsDependents);
                    if (missing != null) { attempt.root = null; Finish(attempt, BootResult.Skipped($"Needs {missing.node.id}, which is unavailable: {missing.result}")); continue; }
                    if (node.dependencies.Any(x => !current[x].Done)) continue;
                    if (node.step.Lane != null && current.Values.Any(x => x != attempt && x.task != null && !x.task.IsCompleted && x.node.step.Lane == node.step.Lane)) continue;
                    Run(attempt);
                }
            }
            PumpDecision();
            if (!completed.Task.IsCompleted && plan.nodes.Where(x => x.settings.Enabled && !x.settings.Background).All(x => current[x].Done)) {
                completed.TrySetResult(true);
            }
            if (!summarized && completed.Task.IsCompletedSuccessfully) Summarize();
            Publish();
        }

        private void Run(Attempt attempt) {
            attempt.state = BootState.Running; attempt.start = timeline;
            var context = new BootContext(this, attempt);
            try {
                if (simulations != null && simulations.TryGetValue(attempt.node.id, out var simulation) && simulation.Mode is not 0) {
                    var delay = simulation.Mode is 2 ? Math.Max(simulation.Delay, 2 * attempt.node.settings.SlowSeconds) : 0;
                    attempt.task = Simulate(context, simulation.Mode, delay, attempt.cancel.Token).AsTask();
                } else attempt.task = attempt.node.step.ExecuteAsync(context, attempt.cancel.Token).AsTask();
            } catch (Exception exception) { Fail(attempt, exception); }

            static async UniTask<BootResult> Simulate(BootContext context, int mode, double delay, CancellationToken token) {
                var start = context.ActiveSeconds;
                while (context.ActiveSeconds - start < delay) await context.NextFrameAsync(token);
                if (mode is 1) return BootResult.Failed(new("EditorSimulation", "Injected", "Execute", "Simulated failure", "This step is using the local Editor failure simulation.", new[] { BootAction.Retry }));
                return BootResult.Succeeded("EditorSimulation");
            }
        }
        private void Settle(Attempt attempt) {
            try {
                if (attempt.task.IsFaulted) Fail(attempt, attempt.task.Exception.InnerException ?? attempt.task.Exception);
                else Finish(attempt, attempt.task.GetAwaiter().GetResult() ?? throw new InvalidOperationException("Step returned no result."));
            } catch (Exception exception) { Fail(attempt, exception); }
        }
        private void TimeOut(Attempt attempt, float limit) {
            var settings = attempt.node.settings;
            attempt.timedOut = true;
            Finish(attempt, BootResult.Failed(new("Bootstrap", "TimeLimit", Phase(attempt), settings.FailureTitle, settings.FailureMessage, attempt.node.step.CanRetry ? new[] { BootAction.Retry } : null,
                exception: new TimeoutException($"The step did not finish within its time limit of {limit} seconds."))));
            attempt.cancel.Cancel();
        }
        private static string Phase(Attempt attempt) => attempt.stage < 0 ? "Execute" : attempt.node.declaration.stages[attempt.stage].Key;
        private void Fail(Attempt attempt, Exception exception) {
            Finish(attempt, BootResult.Failed(new("Managed", exception.GetType().FullName, Phase(attempt),
                attempt.node.settings.FailureTitle, attempt.node.settings.FailureMessage, attempt.node.step.CanRetry ? new[] { BootAction.Retry } : Array.Empty<BootAction>(), exception: exception)));
        }
        private void Finish(Attempt attempt, BootResult result) {
            if (attempt.settled) return;
            // Only this session may cancel an attempt. A step that cancels itself, such as an SDK timeout, would leave the player waiting with no choice.
            if (result.Outcome is BootOutcome.Canceled && !attempt.cancel.IsCancellationRequested) { Fail(attempt, new OperationCanceledException(result.Reason)); return; }
            if (result.Outcome is BootOutcome.Failed) {
                Log(attempt, result);
                if (!attempt.node.settings.AsksPlayer && !attempt.recovering && Handles(result.Failure, BootAction.Continue)) { Recover(attempt, BootAction.Continue); return; }
            }
            attempt.result = result; attempt.settled = true; attempt.end = timeline;
            attempt.state = result.Valid ? BootState.Finished : BootState.WaitingForRecovery;
            attempt.node.step.SetReady(result);
            if (result.Valid) for (var i = 0; i < attempt.fractions.Length; i++) attempt.fractions[i] = 1;
            else {
                attempt.root = result.Failure?.Group ?? attempt.node.id;
                if (result.Outcome is BootOutcome.Failed && !attempt.node.settings.AsksPlayer) Accept(attempt);
            }

            static void Log(Attempt attempt, BootResult result) {
                var failure = result.Failure;
                Debug.LogError($"Bootstrap {attempt.node.id}, attempt {attempt.number}: {failure.Domain}/{failure.Code}\n{failure.Title}: {failure.Message}" + (failure.Exception == null ? "" : "\n" + failure.Exception));
            }
        }
        private static bool Handles(BootFailure failure, BootAction action) => failure.Actions.Contains(action);
        // The game goes on without the step: its outcome stays Failed, and the steps that need it are skipped.
        private static void Accept(Attempt attempt) {
            attempt.accepted = true; attempt.state = BootState.Finished; attempt.root = null;
            for (var i = 0; i < attempt.fractions.Length; i++) attempt.fractions[i] = 1;
        }
        private void Recover(Attempt attempt, BootAction action) {
            attempt.node.step.ResetReady();
            attempt.recovering = true; attempt.limitFrom = attempt.active;
            attempt.settled = false; attempt.state = BootState.Running; attempt.result = null; attempt.root = null;
            try { attempt.task = attempt.node.step.RecoverAsync(action, new BootContext(this, attempt), attempt.cancel.Token).AsTask(); }
            catch (Exception exception) { attempt.task = null; Fail(attempt, exception); }
        }
        private static bool AwaitsDecision(Attempt attempt) => attempt.settled && !attempt.accepted && attempt.root != null && attempt.result?.Outcome is BootOutcome.Failed;
        private void Reset(BootNode node, int number) {
            node.step.Bind(plan.errors.Count > 0 ? new InvalidOperationException("Invalid boot profile: " + string.Join("; ", plan.errors)) : null);
            var attempt = new Attempt { node = node, number = number, state = BootState.Pending, fractions = new float?[node.declaration.stages.Count] };
            current[node] = attempt; history.Add(attempt);
            if (!node.settings.Enabled) Finish(attempt, BootResult.Skipped("Disabled in active profile"));
        }
        private bool Current(Attempt attempt) { return !disposed && current.TryGetValue(attempt.node, out var value) && ReferenceEquals(value, attempt); }

        private void PumpDecision() {
            if (decision != null) UpdateDecision(this);
            if (decisionTask != null && decisionTask.IsCompleted) {
                var task = decisionTask; decisionTask = null;
                if (task.Status is TaskStatus.RanToCompletion) Answer(decision, task.Result);
                else if (!fallback) {
                    fallback = true; errors.Add("Custom decision window failed; retrying with Native.");
                    Debug.LogError("Bootstrap decision window failed; retrying with Native.");
                    OpenDecision(true);
                } else {
                    errors.Add("Native decision window failed; request retained without selecting an action.");
                    Debug.LogError("Bootstrap Native decision window failed; request retained.");
                }
            }
            if (decision == null && !modalBusy) {
                var attempt = current.Values.FirstOrDefault(AwaitsDecision);
                if (attempt != null) {
                    decisionOwner = attempt;
                    modalBusy = true; fallback = false;
                    UpdateDecision(this);
                }
            }
            if (decision == null && !modalBusy && modals.Count > 0) {
                var modal = modals.Dequeue();
                if (!Current(modal.attempt) || modal.token.IsCancellationRequested || modal.attempt.cancel.IsCancellationRequested) { modal.ready.TrySetCanceled(); return; }
                modalBusy = true; modal.attempt.state = BootState.WaitingForPlayer;
                modal.ready.TrySetResult(new Lease(() => posted.Enqueue(() => {
                    modalBusy = false;
                    if (Current(modal.attempt) && !modal.attempt.settled) modal.attempt.state = BootState.Running;
                })));
            }

            static void UpdateDecision(BootSession context) {
                var owner = context.decisionOwner;
                var members = context.current.Values.Where(x => x.root == owner.root && x.result?.Outcome is BootOutcome.Failed).ToArray();
                var affected = members.SelectMany(x => context.Descendants(x.node)).Distinct().Select(x => x.id).ToArray();
                var actions = owner.node.settings.Actions.Distinct().Where(action => members.All(x => x.node.settings.Actions.Contains(action)) && (action is not BootAction.Retry || CanRetry(members))).ToArray();
                // An empty dialog would keep the player on the loading screen for good.
                var empty = actions.Length is 0;
                if (empty) actions = new[] { CanRetry(members) ? BootAction.Retry : BootAction.Continue };
                var choices = actions.Select(action => new BootDecisionChoice(action, owner.node.settings.Label(action))).ToArray();
                if (context.decision != null && context.decisionMembers.SequenceEqual(members) && context.decision.AffectedSteps.SequenceEqual(affected) && context.decision.Choices.Select(x => x.Action).SequenceEqual(choices.Select(x => x.Action))) return;
                if (empty) Debug.LogError($"Bootstrap {owner.node.id}: no recovery action of its profile fits this failure, so the player gets {actions[0]}. Choose the actions in Project Settings > RiseOn > Bootstrap.");
                context.decisionCancel?.Cancel(); context.decisionCancel?.Dispose();
                context.decisionTask = null;
                context.decisionMembers = members;
                context.decision = new() { Session = context.Id, Step = owner.node.id, Attempt = owner.number, Failure = owner.result.Failure, Revision = ++context.failureSerial, Group = owner.root, Title = owner.node.settings.FailureTitle, Message = owner.node.settings.FailureMessage, Choices = Array.AsReadOnly(choices), AffectedSteps = Array.AsReadOnly(affected) };
                context.decisionCancel = CancellationTokenSource.CreateLinkedTokenSource(context.cancel.Token);
                context.OpenDecision(context.fallback);
            }
            static bool CanRetry(Attempt[] members) => members.All(x => x.node.step.CanRetry && Handles(x.result.Failure, BootAction.Retry));
        }
        private void OpenDecision(bool useNative) {
            try {
                var presenter = useNative || window == null ? nativeWindow ??= native() : window;
                decisionTask = presenter.ShowAsync(decision, decisionCancel.Token).AsTask();
            }
            catch (Exception exception) { decisionTask = Task.FromException<BootAction>(exception); }
        }
        internal bool Answer(BootDecisionRequest request, BootAction action) {
            if (disposed || decision == null || !ReferenceEquals(request, decision) || request.Session != Id || request.Attempt != decisionOwner.number || !request.Choices.Any(x => x.Action == action)) return false;

            var members = decisionMembers;
            decisionMembers = Array.Empty<Attempt>();
            CloseDecision();
            if (action is BootAction.Retry) Restart(members);
            else foreach (var owner in members) {
                if (Handles(owner.result.Failure, action)) Recover(owner, action);
                else Accept(owner);
            }
            Publish(); return true;
        }
        private void CloseDecision() {
            decision = null; decisionOwner = null; decisionTask = null; modalBusy = false;
            decisionCancel?.Cancel(); decisionCancel?.Dispose(); decisionCancel = null;
        }
        /// <summary>Runs a failed step again, or the failed steps it waits for, together with the steps that were skipped because of them.</summary>
        internal void Retry(BootStep step) {
            if (disposed) return;
            var needed = new List<BootNode> { plan.nodes.First(x => ReferenceEquals(x.step, step)) };
            for (var i = 0; i < needed.Count; i++) needed.AddRange(needed[i].required.Where(x => !needed.Contains(x)));
            var failed = needed.Select(x => current[x]).Where(x => x.settled && x.result?.Outcome is BootOutcome.Failed && retry?.Contains(x.node) is not true).ToArray();
            if (failed.Length is 0) return;
            var final = failed.FirstOrDefault(x => !x.node.step.CanRetry);
            if (final != null) throw new InvalidOperationException(final.node.step.Name + ": this step cannot run again in this app session. " + final.result);
            if (decision != null && decisionMembers.Any(failed.Contains)) {
                failed = failed.Union(decisionMembers).ToArray();
                decisionMembers = Array.Empty<Attempt>();
                CloseDecision();
            }
            Restart(failed);
            Publish();
        }
        private void Restart(Attempt[] failed) {
            var affected = failed.SelectMany(x => Descendants(x.node)).ToHashSet();
            // Steps that already ran keep their outcome.
            var nodes = plan.nodes.Where(x => failed.Contains(current[x]) || affected.Contains(x) && current[x].task == null && x.settings.Enabled).ToList();
            foreach (var node in nodes) {
                current[node].cancel.Cancel(); current[node].root = null;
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
            if (!started) return BootRunState.Prepared;
            return current.Values.Any(x => x.state is BootState.WaitingForRecovery) ? BootRunState.WaitingForRecovery : BootRunState.Running;
        }
        private void Publish() {
            var states = plan.nodes.Select(node => {
                var a = current[node];
                var stage = a.stage < 0 ? null : node.declaration.stages[a.stage].Key;
                var stageSettings = node.settings.Stages.FirstOrDefault(x => x.Key == stage);
                var weights = node.declaration.stages.Select(s => (double)(node.settings.Stages.FirstOrDefault(x => x.Key == s.Key)?.Weight ?? 1)).ToArray();
                var total = weights.Sum();
                var target = total > 0 ? (float)(a.fractions.Select((p, i) => (p ?? 0) * weights[i]).Sum() / total) : 0;
                return new BootStepSnapshot { Id = node.id, Name = node.step.Name, Owner = node.step.Owner, Enabled = node.settings.Enabled, Background = node.settings.Background, State = a.state, Result = a.result, Stage = stage, Text = Array.AsReadOnly(stageSettings?.Text.ToArray() ?? Array.Empty<string>()), WaitingText = node.settings.WaitingText, Fraction = a.stage < 0 ? null : a.fractions[a.stage], Target = target, Attempt = a.number, WallSeconds = a.wall, ActiveSeconds = a.active, QueueSeconds = a.queue, UserSeconds = a.user, Slow = !a.settled && a.active >= node.settings.SlowSeconds, RootError = a.root };
            }).ToArray();
            var blocking = plan.nodes.Where(x => x.settings.Enabled && !x.settings.Background).ToArray();
            var denominator = blocking.Sum(x => (double)x.settings.Weight);
            var progress = denominator > 0 ? (float)(blocking.Sum(x => (double)x.settings.Weight * states[plan.nodes.IndexOf(x)].Target) / denominator) : (completed.Task.IsCompletedSuccessfully ? 1 : 0);
            progress = completed.Task.IsCompletedSuccessfully ? 1 : Math.Min(progress, .999999f);
            var indeterminate = !completed.Task.IsCompletedSuccessfully && blocking.Any(x => !current[x].settled && current[x].fractions.Any(p => !p.HasValue));
            var next = new BootSnapshot { Profile = profile, Session = Id, Version = version + 1, State = SnapshotState(), Steps = Array.AsReadOnly(states), Target = progress, Indeterminate = indeterminate, Paused = paused, ActiveSeconds = ActiveSeconds, Decision = decision, Errors = Array.AsReadOnly(errors.ToArray()) };
            if (!Same(Snapshot, next)) { Snapshot = next; version++; }
            Report = new() { Profile = profile, ElapsedSeconds = timeline, Session = Id, Source = Application.isEditor ? "Editor" : "Player", Completed = completed.Task.IsCompletedSuccessfully, Errors = Array.AsReadOnly(errors.ToArray()), Attempts = Array.AsReadOnly(history.Select(a => new BootAttemptReport { Step = a.node.id, HasStarted = a.task != null || a.start > 0 || a.result?.Outcome is BootOutcome.Failed, Name = a.node.step.Name, RootError = a.result?.Outcome is BootOutcome.Failed ? a.result.Failure?.Group ?? a.node.id : a.root, ExecutionSource = simulations != null && simulations.TryGetValue(a.node.id, out var simulation) && simulation.Mode is not 0 ? "EditorSimulation" : Application.isEditor ? "Editor" : "Player", Attempt = a.number, Background = a.node.settings.Background, Started = a.start, Ended = a.end, WallSeconds = a.wall, ActiveSeconds = a.active, QueueSeconds = a.queue, UserSeconds = a.user, Result = a.result }).ToArray()) };

            static bool Same(BootSnapshot a, BootSnapshot b) {
                if (a == null || a.State != b.State || a.Target != b.Target || a.Indeterminate != b.Indeterminate || a.Paused != b.Paused || a.ActiveSeconds != b.ActiveSeconds || a.Decision != b.Decision || !a.Errors.SequenceEqual(b.Errors)) return false;
                return a.Steps.Zip(b.Steps, (x, y) => x.State == y.State && x.Result == y.Result && x.Stage == y.Stage && x.Fraction == y.Fraction && x.Target == y.Target && x.Attempt == y.Attempt && x.WallSeconds == y.WallSeconds && x.ActiveSeconds == y.ActiveSeconds && x.QueueSeconds == y.QueueSeconds && x.UserSeconds == y.UserSeconds && x.Slow == y.Slow && x.RootError == y.RootError).All(x => x);
            }
        }
        public void Dispose() {
            if (disposed) return;
            disposed = true; cancel.Cancel();
            foreach (var a in current.Values) {
                a.cancel.Cancel(); if (!a.settled) a.node.step.SetReady(BootResult.Canceled("Session ended"));
            }
            foreach (var frame in frames) frame.Ready.TrySetCanceled();
            frames.Clear();
            while (modals.Count > 0) modals.Dequeue().ready.TrySetCanceled();
            completed.TrySetCanceled();
            if (!summarized) Summarize();
            decisionCancel?.Dispose(); decisionCancel = null;
            if (window is IDisposable cleanup) cleanup.Dispose();
            if (!ReferenceEquals(nativeWindow, window) && nativeWindow is IDisposable nativeCleanup) nativeCleanup.Dispose();
            Publish();
        }
        private void Summarize() {
            summarized = true;
            Debug.Log($"Bootstrap session {Id}: {SnapshotState()}, {current.Values.Count(x => x.result?.Valid is true)}/{current.Count} valid outcomes.");
        }
    }
}