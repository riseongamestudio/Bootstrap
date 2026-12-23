# Shared step

[Overview](../../README.md)

Dev selects ShaderVariantCollection in Bootstrap settings and enables ShaderSdk.Boot in the profile that needs to be warmup. Warmup is off by default, HeavyLocal lane, progress by collection number. Dev profile collection is real because a WarmUp can cause long frames.

Dev installs Addressables 4.2.0+ to use AddressablesSdk.Boot via versionDefines. The step keeps/releases the initialization handle even on error/cancellation, and is skipped in a project without Addressables settings; dev reads PercentComplete as operation progress, not bytes.

Dev installs RiseOn Scene to use scene API and SceneSdk.Boot.Load / Activate pair. Bootstrap only coordinates, does not register scene steps. Dev places all operations that need the Unity scene queue before Load or after Activate because Load holds the native activation gate.
