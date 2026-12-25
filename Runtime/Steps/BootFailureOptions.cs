using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using RiseOn.Platform;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Bootstrap {
    public enum BootFailureAction {
        /// <summary>The game goes on without the step.</summary>
        Continue,
        /// <summary>A popup offers Retry, and Continue when the settings allow it.</summary>
        AskPlayer,
        /// <summary>The game stays on the loading screen.</summary>
        Hold,
        /// <summary>A class of the game decides.</summary>
        Custom
    }

    /// <summary>The game's own answer to a failed step. Choose it in the step's settings with On failure: Custom.</summary>
    [Serializable]
    public abstract class BootFailureHandler {
        public abstract UniTask<BootBranch> HandleAsync(BootFailure failure, BootContext context, CancellationToken token);
    }

    /// <summary>A ready-made answer to "what happens when this step fails" for packs that need nothing special. A pack may derive from it to add settings, or write its own <see cref="BootStepOptions"/>.</summary>
    [Serializable]
    public class BootFailureOptions : BootStepOptions {
        [SerializeField, Tooltip("Continue: the game goes on without the step.\nAsk Player: a popup offers Retry.\nHold: the game stays on the loading screen.\nCustom: a class of the game decides.")]
        private BootFailureAction onFailure;
        [SerializeField, ShowIf(nameof(Asks))] private string title = "Something went wrong";
        [SerializeField, ShowIf(nameof(Asks))] private string message = "Check your internet connection and try again.";
        [SerializeField, ShowIf(nameof(Asks))] private string retryText = "Retry";
        [SerializeField, ShowIf(nameof(Asks)), Min(0), Tooltip("From this failed attempt on, the popup also lets the player go on without the step. 1 offers it at once, 0 never. A step that failed for lack of internet never offers it.")]
        private int continueFromAttempt;
        [SerializeField, ShowIf(nameof(Asks))] private string continueText = "Continue";
        [SerializeReference, ShowIf(nameof(IsCustom)), Tooltip("Derive a class from BootFailureHandler in the game and choose it here.")]
        private BootFailureHandler custom;

        public BootFailureAction OnFailure { get => onFailure; set => onFailure = value; }
        public string Title { get => title; set => title = value; }
        public string Message { get => message; set => message = value; }
        public string RetryText { get => retryText; set => retryText = value; }
        /// <summary>The failed attempt from which the popup also offers Continue: 1 at once, 0 never.</summary>
        public int ContinueFromAttempt { get => continueFromAttempt; set => continueFromAttempt = value; }
        public string ContinueText { get => continueText; set => continueText = value; }
        public BootFailureHandler Custom { get => custom; set => custom = value; }
        private bool Asks => onFailure is BootFailureAction.AskPlayer;
        private bool IsCustom => onFailure is BootFailureAction.Custom;

        public override UniTask<BootBranch> HandleFailureAsync(BootFailure failure, BootContext context, CancellationToken token) => onFailure switch {
            BootFailureAction.AskPlayer => AskAsync(failure, context, token),
            BootFailureAction.Hold => UniTask.Never<BootBranch>(token),
            BootFailureAction.Custom => custom.HandleAsync(failure, context, token),
            _ => UniTask.FromResult(BootBranch.Continue)
        };
        private async UniTask<BootBranch> AskAsync(BootFailure failure, BootContext context, CancellationToken token) {
            var retry = context.CanRetry;
            var actions = new List<PlatformAlertAction>();
            // When another attempt cannot help, Continue is the only useful answer.
            if (!retry || !failure.IsOffline && continueFromAttempt > 0 && context.Attempt >= continueFromAttempt) actions.Add(new PlatformAlertAction(BootstrapSdk.Localized(continueText), PlatformAlertActionStyle.Cancel));
            if (retry) actions.Add(new PlatformAlertAction(BootstrapSdk.Localized(retryText)));
            using (context.WaitForPlayer()) {
                var chosen = await PlatformSdk.ShowAlertAsync(new PlatformAlert(BootstrapSdk.Localized(title), BootstrapSdk.Localized(message), actions), token);
                return retry && chosen == actions.Count - 1 ? BootBranch.Retry : BootBranch.Continue;
            }
        }
        public override IEnumerable<string> Validate() {
            if (IsCustom && custom == null) yield return "On failure is Custom: choose the class that decides.";
            if (!Asks) yield break;
            if (string.IsNullOrWhiteSpace(title)) yield return "The failure popup needs a title.";
            if (string.IsNullOrWhiteSpace(message)) yield return "The failure popup needs a message.";
            if (string.IsNullOrWhiteSpace(retryText)) yield return "The failure popup needs a Retry text.";
            if (string.IsNullOrWhiteSpace(continueText)) yield return "The failure popup needs a Continue text.";
        }
    }
}