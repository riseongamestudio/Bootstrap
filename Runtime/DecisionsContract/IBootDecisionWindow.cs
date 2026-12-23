using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace RiseOn.Bootstrap {
    public interface IBootDecisionWindow {
        UniTask<BootAction> ShowAsync(BootDecisionRequest request, CancellationToken token);
    }
    public sealed class BootDecisionChoice {
        public BootAction Action { get; }
        public string Label { get; }
        internal BootDecisionChoice(BootAction action, string label) { Action = action; Label = label; }
    }
    public sealed class BootDecisionRequest {
        public long Session { get; internal set; }
        public string Step { get; internal set; }
        public int Attempt { get; internal set; }
        /// <summary>What went wrong, as the step reported it.</summary>
        public BootFailure Failure { get; internal set; }
        public string Group { get; internal set; }
        public long Revision { get; internal set; }
        public string Title { get; internal set; }
        public string Message { get; internal set; }
        public IReadOnlyList<BootDecisionChoice> Choices { get; internal set; } = Array.Empty<BootDecisionChoice>();
        public IReadOnlyList<string> AffectedSteps { get; internal set; } = Array.Empty<string>();
    }
}