# Boot steps

[Overview](../../README.md)

For pack authors who write a step, and for game code that waits for one.

## Write a step

- Expose one `BootStep` object from the SDK, for example `SomeSdk.Boot`. The generator finds it. Without a static reference it creates the step through a parameterless constructor.
- `CreateDefaults()` returns the settings a new profile starts with. The profile owns every change after that; do not copy them into the pack's own settings.
- `Declare` lists stages with `Stages<StageEnum>()`, and other steps with `Requires` or `After`. `Requires(OtherSdk.Boot)`: this step cannot work without the other one. `After(OtherSdk.Boot)`: this step only runs later, also when the other one failed.
- `ExecuteAsync` reports `Begin(Stage.X)`, then `Progress(0..1)` or `Indeterminate()`. A worker thread may report through the context; Unity API calls stay on the main thread.
- The step that starts gameplay calls `declaration.RequiresBlockingSteps()`. It then waits for every enabled step that is not in the background, including steps of other packs.
- Do not wait for `BootstrapSdk.WhenReady()` inside a step.

## Report a failure

Return `BootResult.Failed` with a stable domain and code, the phase, and a title and message for the log. Pass `canRetry: false` when another attempt in this session cannot help, and `offline: true` when the cause is no internet, so that the popup offers only Retry. Exceptions and the time limit become failures too. The original exception stays in the report. Do not put personal data in a message.

## Handle a failure

Your pack owns what happens next. Choose the least that fits:

1. Nothing to offer: do nothing. The game goes on, the outcome stays `Failed`, and steps that need this one are skipped.
2. The usual choices: set `CanRetry` and give the step the ready-made options.

   ```csharp
   public override bool CanRetry => true;

   public override BootStepSettings CreateDefaults() {
       var settings = BootSettings.Stage("Connect", "Connecting");
       settings.Options = new BootFailureOptions { OnFailure = BootFailureAction.AskPlayer, ContinueFromAttempt = 3 };
       return settings;
   }
   ```

3. More settings: derive from `BootFailureOptions`, or from `BootStepOptions` when its fields do not fit. Mark the class `[Serializable]`. Its fields show inside the step on the Bootstrap page, with Odin attributes, and `Validate` reports what is missing. Read them in the step with `context.Options<MyOptions>()`.
4. Your own handling: override `HandleFailureAsync` in the step. Show any popup there and return a `BootBranch`. Hold `using (context.WaitForPlayer())` while the player reads it, so that time does not count as work.

`BootBranch.ContinueWith(BootResult.Degraded("Cached values", postcondition: true))` lets the steps that need this one run on your fallback.

Pick the default from the game's side: what does the game lose when it starts without this step? Hold the player only when that is worth it. The game can always start without a step, so the pack's API must return a clear error, not hang, when its step failed.

## Use a step

- `await SomeSdk.Boot.WhenReady()` waits for the outcome, which comes after a failure has been answered. Canceling the wait does not cancel the step.
- `SomeSdk.Boot.Result` is that outcome, or null while the step runs.
- `await SomeSdk.Boot.RetryAsync()` runs a failed step again, also after boot finished.
- Calling these before boot starts is fine for a wait; a step that no profile knows throws `InvalidOperationException`.
