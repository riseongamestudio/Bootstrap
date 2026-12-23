using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace RiseOn.Bootstrap {
    /// <summary>Settings a pack adds to its own step. Set them on <see cref="BootStepSettings.Options"/> in CreateDefaults; they appear inside the step in Project Settings > RiseOn > Bootstrap.</summary>
    [Serializable]
    public abstract class BootStepOptions {
        /// <summary>Decides what happens after the step failed. See <see cref="BootStep.HandleFailureAsync"/>.</summary>
        public virtual UniTask<BootBranch> HandleFailureAsync(BootFailure failure, BootContext context, CancellationToken token) => UniTask.FromResult(BootBranch.Continue);
        /// <summary>Problems to show in the settings page and to stop a build with.</summary>
        public virtual IEnumerable<string> Validate() { yield break; }
        internal BootStepOptions Copy() => (BootStepOptions)JsonUtility.FromJson(JsonUtility.ToJson(this), GetType());
    }
}