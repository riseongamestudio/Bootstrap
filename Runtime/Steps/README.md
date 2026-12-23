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

Return `BootResult.Failed` with a stable domain and code, the phase, a title and message for the player, and the actions the step itself handles:

- `Retry`: the step can run again. Set `CanRetry` too.
- `Continue` or `Skip`: `RecoverAsync` puts the pack in a usable reduced state, for example cached values. Return `Degraded` with `postcondition: true` when steps that need this one may still run.

Do not decide for the game. The game can continue without any step, also one that offers only Retry: the outcome then stays `Failed` and the steps that need it are skipped. The pack's API must therefore return a clear error, not hang, when its step failed.

The original exception stays in the report. Do not put personal data in a message.

## Use a step

- `await SomeSdk.Boot.WhenReady()` waits for the outcome. Canceling the wait does not cancel the step.
- `SomeSdk.Boot.Result` is that outcome, or null while the step runs.
- `await SomeSdk.Boot.RetryAsync()` runs a failed step again, also after boot finished.
- Calling these before boot starts is fine for a wait; a step that no profile knows throws `InvalidOperationException`.
