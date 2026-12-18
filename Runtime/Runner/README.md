# Lifecycle and recovery

The maintainer keeps the SubsystemRegistration reset run/readiness/PlayerLoop, AfterAssembliesLoaded register catalog. Auto AfterSceneLoad selects the active scene profile and calls the correct BootstrapSdk.Start port. Start freezes the profile, creates a BootRun and turns on the runner; same profile returns same reference, different profile is rejected. There is no longer a separate prepareBeforeSceneLoad pipeline.

Runner interleave independent branches on Unity threads, one task per lane. Completed only considers the blocking step. Incorrect configuration fault Completed and readiness; SDK error keeps failure/dependency/recovery in Snapshot/Report. Snapshot/report has Profile, Session, attempts, active/wall/queue/user wait, source and background jobs. Active clock removes background/modal apps; timer SDK belongs to the SDK.

The maintainer receives the correct choice request/session/attempt/revision once. Retry waits for the old task to settle before resetting the branch; old context is dropped. Windows own errors are logged and tried Native; Native error keeps request. Scene reload does not own the session; teardown only removes Boot's PlayerLoop node.
