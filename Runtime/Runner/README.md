# Boot runner

[Overview](../../README.md)

For maintainers of this package.

- `SubsystemRegistration` resets the run. `AfterAssembliesLoaded` registers the catalog. `AfterSceneLoad` starts boot with the scene's profile when Auto start is on.
- `BootstrapSdk.Start` freezes the profile and creates one `BootRun`. The same profile returns the same run; another profile is rejected.
- Independent steps run interleaved on the main thread, one at a time per lane.
- Readiness counts blocking steps only. A step is done when its result is valid, or when the game accepted its failure. An invalid profile faults readiness.
- A dependency that is done but does not allow dependents skips the steps that `Requires` it. Steps that only come later in the order still run.
- The slow warning and the time limit count active time: not time in the background, in a queue or in a dialog of the step.
- Retry waits for the old task to end, except after a time limit, and drops its context. It runs the failed steps and the steps that were skipped because of them. Steps that already ran keep their outcome.
- A failed step stays unsettled until its handler answers. A handler that throws is logged and counts as Continue. Retry from code cancels a handler that still waits.
- Loading another scene does not end the session. Teardown removes only the package's own player loop entry.
