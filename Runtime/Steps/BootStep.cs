using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace RiseOn.Bootstrap {
    public abstract class BootStep {
        private static readonly List<WeakReference<BootStep>> instances = new();
        private TaskCompletionSource<BootResult> ready = NewReady();
        private bool bound, included;
        private Exception bindingError;
        protected BootStep() { lock (instances) instances.Add(new(this)); }
        /// <summary>Creates pack defaults. Runtime scheduling belongs to the selected boot profile.</summary>
        public abstract BootStepSettings CreateDefaults();
        public virtual string Name => GetType().Name;
        public virtual string Owner => GetType().Assembly.GetName().Name;
        public virtual string Lane => null;
        public virtual bool CanRetry => false;
        public abstract void Declare(BootDeclaration declaration);
        public abstract Task<BootResult> ExecuteAsync(BootContext context, CancellationToken token);
        public virtual Task<BootResult> RecoverAsync(BootAction action, BootContext context, CancellationToken token) {
            throw new InvalidOperationException("This step does not implement this recovery action.");
        }
        public virtual IEnumerable<string> Validate() { yield break; }
        public virtual IEnumerable<string> ValidateProfile(BootStepSettings settings, Func<BootStep, BootStepSettings> find) { yield break; }

        /// <summary>Returns this attempt's outcome. Canceling the waiter leaves the app session running.</summary>
        public Task<BootResult> WhenReady(CancellationToken token = default) {
            if (!bound) throw new InvalidOperationException(BootstrapSdk.Session == null ? Name + ": boot has not been activated. Call BootstrapSdk.Start(profile), or wait until Auto has activated boot after the first scene loads." : Name + ": this step is not registered in the active boot run. Inspect BootstrapSdk.Report errors.");
            if (!included) throw new InvalidOperationException(Name + ": this step is disabled in the active boot profile.");
            if (bindingError != null) return Task.FromException<BootResult>(bindingError);
            return token.CanBeCanceled ? Wait(ready.Task, token) : ready.Task;

            static async Task<BootResult> Wait(Task<BootResult> task, CancellationToken token) {
                var canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using (token.Register(() => canceled.TrySetCanceled(token))) {
                    if (await Task.WhenAny(task, canceled.Task) != task) await canceled.Task;
                    return await task;
                }
            }
        }
        internal void ResetReady() {
            ready.TrySetResult(BootResult.Canceled("Attempt superseded"));
            ready = NewReady();
        }
        internal void Bind(bool enabled, Exception error = null) { if (bound) ResetReady(); bound = true; included = enabled; bindingError = error; }
        internal void ResetSession() { ResetReady(); bound = included = false; bindingError = null; }
        internal static void ResetInstances() {
            lock (instances) {
                for (var i = instances.Count - 1; i >= 0; i--) {
                    if (instances[i].TryGetTarget(out var step)) step.ResetSession();
                    else instances.RemoveAt(i);
                }
            }
        }
        internal void SetReady(BootResult result) { ready.TrySetResult(result); }
        private static TaskCompletionSource<BootResult> NewReady() { return new(TaskCreationOptions.RunContinuationsAsynchronously); }
    }

    public sealed class BootDeclaration {
        internal readonly List<BootStep> required = new();
        internal bool blockingSteps;
        internal readonly List<BootStageDefinition> stages = new();
        public void Requires(BootStep step) {
            if (step == null) throw new ArgumentNullException(nameof(step));
            required.Add(step);
        }
        /// <summary>Requires every other enabled, non-background step before handing control to gameplay.</summary>
        public void RequiresBlockingSteps() { blockingSteps = true; }
        public void Stages<T>() where T : struct, Enum {
            if (!BootCatalog.stageTypes.TryGetValue(typeof(T), out var values))
                throw new InvalidOperationException($"Stage enum {typeof(T)} is missing generated metadata. Use a direct Stages<EnumType>() declaration.");
            if (stages.Count > 0) throw new InvalidOperationException("Declare one stage enum per step.");
            stages.AddRange(values);
        }
    }

    public enum BootOutcome { Succeeded, NotApplicable, Skipped, Degraded, Failed, Canceled }
    public enum BootState { Pending, Running, WaitingForPlayer, WaitingForRecovery, BlockedByDependency, Finished }
    public enum BootRunState { Prepared, Running, WaitingForRecovery, Completed, Invalid, Canceled }
    public enum BootAction { Retry, Continue, Skip }

    public sealed class BootResult {
        public BootOutcome Outcome { get; }
        public string Reason { get; }
        public string Source { get; }
        public bool AllowsDependents { get; }
        public BootFailure Failure { get; }
        internal bool Valid => Outcome is BootOutcome.Succeeded or BootOutcome.Skipped or BootOutcome.NotApplicable or BootOutcome.Degraded;
        private BootResult(BootOutcome outcome, string reason, string source, bool allows, BootFailure failure = null) {
            Outcome = outcome; Reason = reason; Source = source; AllowsDependents = allows; Failure = failure;
        }
        public static BootResult Succeeded(string source = null) { return new(BootOutcome.Succeeded, null, source, true); }
        public static BootResult Skipped(string reason, bool postcondition = false) { return new(BootOutcome.Skipped, Required(reason), null, postcondition); }
        public static BootResult NotApplicable(string reason, bool postcondition = false) { return new(BootOutcome.NotApplicable, Required(reason), null, postcondition); }
        public static BootResult Degraded(string source, bool postcondition) { return new(BootOutcome.Degraded, null, Required(source), postcondition); }
        public static BootResult Failed(BootFailure failure) { return new(BootOutcome.Failed, null, null, false, failure ?? throw new ArgumentNullException(nameof(failure))); }
        public static BootResult Canceled(string reason) { return new(BootOutcome.Canceled, Required(reason), null, false); }
        private static string Required(string value) { return string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("A reason or source is required.") : value; }
    }

    public sealed class BootFailure {
        public string Domain { get; }
        public string Code { get; }
        public string Phase { get; }
        public string Group { get; }
        public string Title { get; }
        public string Message { get; }
        public Exception Exception { get; }
        public IReadOnlyList<BootAction> Actions { get; }
        public BootFailure(string domain, string code, string phase, string title, string message, IEnumerable<BootAction> actions, string group = null, Exception exception = null) {
            if (string.IsNullOrWhiteSpace(domain) || string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(message))
                throw new ArgumentException("Failure domain, code, title, and message are required.");
            Domain = domain; Code = code; Phase = phase; Title = title; Message = message; Group = group; Exception = exception;
            var choices = new List<BootAction>(actions ?? Array.Empty<BootAction>());
            if (choices.Exists(x => x is not (BootAction.Retry or BootAction.Continue or BootAction.Skip)) || new HashSet<BootAction>(choices).Count != choices.Count)
                throw new ArgumentException("Failure actions must be known and unique.");
            Actions = choices.AsReadOnly();
        }
    }
}