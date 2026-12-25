using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace RiseOn.Bootstrap {
    public abstract class BootStep {
        private static readonly List<WeakReference<BootStep>> instances = new();
        private TaskCompletionSource<BootResult> ready = NewReady();
        private bool bound;
        protected BootStep() { lock (instances) instances.Add(new(this)); }
        /// <summary>Creates pack defaults. Runtime scheduling belongs to the selected boot profile.</summary>
        public abstract BootStepSettings CreateDefaults();
        public virtual string Name => GetType().Name;
        public virtual string Owner => GetType().Assembly.GetName().Name;
        public virtual string Lane => null;
        /// <summary>Whether the step can run again in this app session.</summary>
        public virtual bool CanRetry => false;
        public abstract void Declare(BootDeclaration declaration);
        public abstract UniTask<BootResult> ExecuteAsync(BootContext context, CancellationToken token);
        /// <summary>Decides what happens after a failure: a failed result, an exception or the time limit. The step's options decide unless a pack overrides this.
        /// It may show a popup, wait, or never answer to hold the game; boot waits for the answer without a time limit.</summary>
        public virtual UniTask<BootBranch> HandleFailureAsync(BootFailure failure, BootContext context, CancellationToken token) =>
            context.Options<BootStepOptions>()?.HandleFailureAsync(failure, context, token) ?? UniTask.FromResult(BootBranch.Continue);
        public virtual IEnumerable<string> Validate() { yield break; }
        public virtual IEnumerable<string> ValidateProfile(BootStepSettings settings, Func<BootStep, BootStepSettings> find) { yield break; }

        /// <summary>This step's latest outcome, or null while it has not finished.</summary>
        public BootResult Result => ready.Task.IsCompletedSuccessfully ? ready.Task.Result : null;

        /// <summary>Waits for this step's outcome; it may be called before boot starts. A failed, disabled or unsupported step returns its outcome.
        /// Canceling stops only this wait. A step that is not part of the running boot throws.</summary>
        public UniTask<BootResult> WhenReady(CancellationToken token = default) {
            if (token.IsCancellationRequested) return UniTask.FromCanceled<BootResult>(token);
            if (Result is { } result) return UniTask.FromResult(result);
            if (!bound && BootstrapSdk.Session != null) throw NotRegistered();
            BootstrapSdk.ExpectStart(Name);
            var wait = ready.Task.AsUniTask();
            return token.CanBeCanceled ? wait.AttachExternalCancellation(token) : wait;
        }
        /// <summary>Runs this step again after it failed, also when the game already started without it, for example when the player is back online.
        /// Failed steps it needs run first, and steps that were skipped because of it follow. Returns the new outcome, or the current one when nothing failed.
        /// Throws when a failed step does not support Retry.</summary>
        public UniTask<BootResult> RetryAsync(CancellationToken token = default) {
            if (!bound || BootstrapSdk.Session == null) throw NotRegistered();
            BootstrapSdk.Session.Retry(this);
            return WhenReady(token);
        }
        private InvalidOperationException NotRegistered() => new(Name + ": this step is not registered in the running boot. Inspect BootstrapSdk.Report.Errors.");
        internal void ResetReady() {
            ready.TrySetResult(BootResult.Canceled("Attempt superseded"));
            ready = NewReady();
        }
        internal void Bind(Exception error = null) {
            if (bound && Result != null) ResetReady();
            bound = true;
            if (error != null) SetReady(BootResult.Failed(new BootFailure("Bootstrap", "InvalidProfile", "Prepare", "Startup is not configured", error.Message, false, error)));
        }
        internal void ResetSession() { ResetReady(); bound = false; }
        /// <summary>Ends waits that began before boot started on steps the started boot does not contain.</summary>
        internal static void RejectUnregistered() {
            lock (instances) foreach (var instance in instances) if (instance.TryGetTarget(out var step) && !step.bound) {
                step.ready.TrySetException(step.NotRegistered());
                _ = step.ready.Task.Exception; // Observed: a step nobody waits for is not an error.
            }
        }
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
        internal readonly List<BootStep> required = new(), after = new(), extended = new();
        internal bool blockingSteps;
        internal readonly List<BootStageDefinition> stages = new();
        /// <summary>This step cannot work without the other one: it waits for it, and is skipped when the game goes on without it.</summary>
        public void Requires(BootStep step) {
            if (step == null) throw new ArgumentNullException(nameof(step));
            required.Add(step);
        }
        /// <summary>This step completes the other one, as a cloud save completes the save on the device: it requires that step, and every step that requires that step requires this one too, without knowing about it.
        /// Dependents do not get this step while the profile disables it, or runs it in the background of a blocking step.</summary>
        public void Extends(BootStep step) {
            if (step == null) throw new ArgumentNullException(nameof(step));
            extended.Add(step);
        }
        /// <summary>This step runs after the other one, whatever its outcome. The order does not apply while the profile disables the other step, or runs it in the background of a blocking step.</summary>
        public void After(BootStep step) {
            if (step == null) throw new ArgumentNullException(nameof(step));
            after.Add(step);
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
    public enum BootState { Pending, Running, HandlingFailure, WaitingForPlayer, Finished }
    public enum BootRunState { Prepared, Running, Completed, Invalid, Canceled }

    /// <summary>What boot does after a step failed.</summary>
    public readonly struct BootBranch {
        internal readonly bool retry;
        internal readonly BootResult result;
        private BootBranch(bool retry, BootResult result) { this.retry = retry; this.result = result; }
        /// <summary>Runs the step again.</summary>
        public static BootBranch Retry => new(true, null);
        /// <summary>Goes on without the step: its outcome stays Failed, and the steps that need it are skipped.</summary>
        public static BootBranch Continue => default;
        /// <summary>Goes on with another outcome, for example play without signing in.</summary>
        public static BootBranch ContinueWith(BootResult result) => new(false, result ?? throw new ArgumentNullException(nameof(result)));
    }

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
        public override string ToString() {
            if (Failure != null) return Outcome + " " + Failure;
            var detail = Reason ?? Source;
            return detail == null ? Outcome.ToString() : Outcome + ": " + detail;
        }
    }

    public sealed class BootFailure {
        public string Domain { get; }
        public string Code { get; }
        public string Phase { get; }
        public string Title { get; }
        public string Message { get; }
        public Exception Exception { get; }
        /// <summary>False when running the step again cannot help, such as a missing configuration.</summary>
        public bool CanRetry { get; }
        /// <summary>True when the step failed because there is no internet. The popup then offers only Retry, however often it failed.</summary>
        public bool IsOffline { get; }
        public BootFailure(string domain, string code, string phase, string title, string message, bool canRetry = true, Exception exception = null, bool offline = false) {
            if (string.IsNullOrWhiteSpace(domain) || string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(message))
                throw new ArgumentException("Failure domain, code, title, and message are required.");
            Domain = domain; Code = code; Phase = phase; Title = title; Message = message; CanRetry = canRetry; Exception = exception; IsOffline = offline;
        }
        public override string ToString() => Domain + "." + Code + ": " + Message;
    }
}