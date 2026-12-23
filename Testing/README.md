# Harness for author pack

[About overview](../README.md)

The test author references RiseOn.Bootstrap.Testing; Editor tests add RiseOn.Bootstrap.Testing.Editor. Fixture set `[PrebuildSetup("RiseOn.Bootstrap.Testing.BootTestSetup")]` so that the marker comes before the hooks, including the Player test. Marker goes to Resources of build test, cleanup with post-build/run-finished/error/quitting. Builds often have stale markers that are blocked by the validator.

The author adds `com.riseon.bootstrap` and the package being tested to `testables` in the test project manifest so that Unity compiles the test/harness assemblies. Do not include this test configuration in the game release manifest.

Create `new BootHarness(step, fakeDependency)`, then call `Start`, `Tick(seconds)`, `Pause` and `Retry(step)`. To answer a failure in a test, override `HandleFailureAsync` in the fake step. The harness has its own clock, snapshot and report, and does not touch `BootstrapSdk`. The generator registers stage metadata for the test assembly; the harness does not register fake steps in the production catalog.

When the production default steps are turned off (like Scene pairs), the test author transmits a `new BootHarness(schedules, steps)` with a `BootStepSettings` for each step in the same order; The harness copies the schedule to the isolated profile, without modifying the pack's business settings or defaults.

Fake SDK is in the test assembly. Do not detect runtime by batchmode, UNITY_INCLUDE_TESTS or NUnit presence. After testing Play, you often have to reboot.
