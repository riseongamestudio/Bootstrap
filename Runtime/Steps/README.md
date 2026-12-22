# Steps have styles

[Overview](../../README.md)

The pack author declares a concrete BootStep object in the SDK, for example SomeSdk.Boot. Getter just returns object. The generator uses that reference; If there is no static reference, the generator holds an instance via a parameterless accessible constructor.

CreateDefaults() returns the pack's new calendar configuration; Bootstrap profile owns all overrides. Do not save calendars in business settings. Declare only declares Requires(OtherSdk.Boot) and Stages <StageEnum> (). Text/weight has an entry for each enum member with a unique value. ExecuteAsync reports Begin(Stage.X), Progress(0..1) or Indeterminate(). Callback worker reports state via context; The Unity API must be in the Unity thread.

The author of the gameplay handover step calls declaration.RequiresBlockingSteps(). Graph creates real dependencies to all other steps that are Enabled and not Backgrounded, including steps declared in other packs; settings Bootstrap displays each Required line. Dev sets data needed before gameplay to blocking, work after gameplay to Background. Validator blocks background handoff and dependency loop when a blocking step waits for handoff. Contract does not wait for BootstrapSdk.WhenReady() inside step.

The consumer calls SomeSdk.Boot.WhenReady() after activation to get the current outcome attempt, then checks the capability. Before activating or deactivating a step in the profile, report an InvalidOperationException immediately. Canceling the waiter does not cancel the step. After Retry, call again to get a new task attempt. If an API pack is not ready, it must return a clear error.

The error author provides valid domain/code/phase, title/message and action. Settings only narrows actions. Retry requires CanRetry; Continue/Skip calls RecoverAsync with a true postcondition. Degraded needs source, Skipped/NotApplicable needs reason. The original exception is kept in the report; Consumers do not log/upload sensitive payloads.
