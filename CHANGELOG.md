# Changelog

Format [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), version according to [Semantic Versioning](https://semver.org/).

## [10.1.2] - 2026-12-28

- The Editor simulation of a step belongs to this project. Before, it changed every project on the computer.

## [10.1.1] - 2026-12-25

- A checkout that changes line endings, which Git does on Windows, no longer makes the generated profile keys look edited or out of date.

## [10.1.0] - 2026-12-25

- `BootFailure` takes `offline: true` for a step that failed because there is no internet. **Ask Player** then offers only Retry, whatever **Continue From Attempt** says. Consent 10.1 and Ads 13.2 use it, so players without internet no longer get into the game.

## [10.0.0] - 2026-12-25

- **Breaking:** the Addressables step moved to the new pack `com.riseon.addressable`, which also says what went wrong in its own words. Install it and replace `AddressablesSdk.Boot` with `AddressableSdk.Boot` from `RiseOn.Addressable`. `com.riseon.localization` and `com.riseon.ui` bring it by themselves.
- **Breaking:** the shader warmup step and `ShaderSdk` are gone. To warm up shaders, record a `GraphicsStateCollection` and warm it up in a step of the game.
- Added `declaration.Extends(step)` for a step that finishes the work of another one, like cloud saves on top of local saves. Whoever requires that other step now requires the extension too, without knowing it.

## [9.2.0] - 2026-12-24

- The ready-made popup comes from `com.riseon.platform`, which replaces `com.riseon.core.platformkit`. In the Editor it looks like the build target's own dialog.

## [9.1.1] - 2026-12-23

- Every message that stops a build names the settings page and the button that fixes it.

## [9.1.0] - 2026-12-23

- Add `BootstrapSdk.Translate`, which translates the texts of the loading view and the failure popup.

## [9.0.0] - 2026-12-23

Bootstrap is only the frame that declares and runs steps. The pack that owns a step handles its failure, popup included.

- **Breaking:** override `BootStep.HandleFailureAsync` to answer a failure with `BootBranch.Retry`, `BootBranch.Continue` or `BootBranch.ContinueWith(result)`. It replaces `RecoverAsync`. Any failure reaches it: a failed result, an exception, a step that canceled itself, the time limit.
- **Breaking:** a step's own settings go in a `BootStepOptions` class, set in `CreateDefaults()` and shown inside the step on the Bootstrap page. They replace **On failure**, **Recovery actions** and the failure, Retry, Continue and Skip texts, which every step used to have. Values saved in those fields are not carried over.
- Add `BootFailureOptions`, ready-made options a pack may use: Continue, Ask Player, Hold, or Custom with a `BootFailureHandler` class of the game.
- **Breaking:** the decision window, `BootDecisionView`, **Custom Decision View**, `BootAction` and grouped failures are gone. Independent steps that fail together each handle their own failure.
- **Breaking:** `BootFailure` no longer takes actions or a group. Pass `canRetry: false` for a failure that another attempt cannot fix.
- **Breaking:** `using (context.WaitForPlayer())` replaces `await context.WaitForPlayerAsync(token)`. Bootstrap no longer makes steps wait for each other to talk to the player.
- **Breaking:** `BootState.HandlingFailure` replaces `WaitingForRecovery` and `BlockedByDependency`; a step that waits for another one stays `Pending`.
- `WhenReady()` of a failed step completes when its failure has been answered, not before.
- The loading view reads the system theme when it opens and when the app returns, no longer every frame.
- An Addressables failure asks the player to retry by default.

## [8.0.1] - 2026-12-23

- A player build of a project that installed Addressables without creating its settings no longer shows "Startup failed". The step is skipped, as in the editor.

## [8.0.0] - 2026-12-23

- The game decides what a failure means. **Continue** and **Skip** work for every step, also when its pack offers only Retry. The outcome stays `Failed`, and steps that need it are skipped.
- **On failure** per step: Automatic, Ask the player or Continue. Automatic asks for a blocking step and continues for a background step.
- **Time limit** per step fails a step that never answers. Zero, the default, waits as before.
- `step.RetryAsync()` runs a failed step again, also after the game started without it. Steps that were skipped because of it follow.
- `declaration.After(step)` orders two steps without making one depend on the outcome of the other.
- `BootDecisionRequest.Failure` is the `BootFailure`, so a custom view can decide by cause. `BootDecisionView.ShowNativeAsync` passes a request to the native dialog, and a view without a layout may decide in code only.
- A failure with no usable recovery action no longer leaves the player on the loading screen: the dialog offers Retry, or Continue when Retry is impossible.
- Steps that need a skipped or continued step no longer wait forever.
- A new step setting offers Retry and Continue. Steps saved in a profile keep their actions.
- **Breaking:** `BootStepSettings.ShowBackgroundErrors` is gone. Set **On failure** to Ask the player for a background step whose error the player must see. It used to open a dialog over the game by default.
- **Breaking:** `BootDecisionRequest.Failure` was a number. Use `Revision` to tell requests apart.
- Declare the dependency on `com.unity.ugui`, which the loading view uses.

## [7.0.0] - 2026-12-23

- **Breaking:** the settings field "Decision View Custom" is now "Custom Decision View" (`customDecisionView`); assign it again.
- `BootResult` and `BootFailure` print their outcome, code and message.
- The loading view shows no text instead of "Ready" when no step has any.
- **Breaking:** `BootStep.ExecuteAsync` and `RecoverAsync` return `UniTask<BootResult>`. Change `Task` to `UniTask` in your own steps.
- **Breaking:** `BootstrapSdk.WhenReady()` and `BootstrapSdk.IsReady` replace `Completed`.
- `step.WhenReady(token)` waits for one step and returns its outcome, also when it failed or is disabled. `step.Result` is that outcome, or null until the step ends.
- A wait logs a warning after 10 seconds when boot has not started, with what to do.
- A step that cancels itself, for example on an SDK timeout, counts as failed and offers Retry. It used to leave the player on the loading screen with no choice.
- A failed boot step logs its title, message and exception, not only its code.
- `BootLoadingView` sets the sorting order only on its own Canvas, never on a parent one.
- `BootSettingsNavigation.DrawLink` is the shared link from a pack's settings page to its Boot step.
- The Android library compiles with the game's own SDK version, so a fresh Unity install needs no extra Android platform.

## [6.0.12] - 2026-12-20

- Add typed headless Bootstrap settings creation and profile Apply actions through the Core AI CLI, with complete output paths, stale-plan checks and idempotent retries. Profile renames/removals fail before interactive caller analysis.
- Share exact generated profile bytes with production Apply and preserve the last checkpoint on no-op requests.
- Add NUnit coverage for action discovery, strict input, collision safety, read-only previews, byte parity and stale authoring/files/checkpoints.
- Pin lint and release workflows to verified UPM tooling `f1e29294282e631523e2fdf76ae2eb377dcba9ce`.

## [6.0.11] - 2026-12-19

- Update the Unity 6.7 dependency closure to Core 8.0.19.
- Keep the Odin Inspector requirement at `ODIN_INSPECTOR_4_1`.

## [6.0.2] - 2026-12-18

- Remove the direct uGUI registry dependency; Bootstrap uses UI Toolkit and Unity built-in UI references.


## [6.0.1] - 2026-12-17

- **Breaking:** Unity 6000.7.0f1 is now the minimum supported Editor version.

## [5.0.0] - 2026-12-16

### Changed

- Breaking rename for `com.riseon.bootstrap@5.0.0`: replace package ID `com.riseon.bootstrap` with `com.riseon.bootstrap`. Use namespace `RiseOn.Bootstrap` and `BootstrapSdk`. Update assembly references and singular RiseOn settings/resource paths together. No compatibility aliases are provided.
- Settings group registered steps and recovery actions, fold complex profile/scene rows, show read-only step sources, and provide profile/status-text duplication through context menus. Runtime scheduling and profile-key transactions are unchanged.
- Preserve actual UnityEngine.UI assembly references and the applied loading-sprite importer metadata.
- Reject reserved C# keywords before either Boot Step template script is written. Ordinary and contextual class names remain valid.

### Changed

- Breaking rename for `com.riseon.bootstrap@5.0.0`: replace package ID `com.riseon.bootstrap` with `com.riseon.bootstrap`. Use namespace `RiseOn.Bootstrap` and `BootstrapSdk`. Update assembly references and singular RiseOn settings/resource paths together. No compatibility aliases are provided.

## [4.0.3] - 2026-12-12

- Generated boot catalog assemblies are processed by UnityLinker even when no scene or other runtime assembly references their step types. Runtime registration callbacks keep disabled default steps available for strict profile validation in stripped players.
- An existing assembly-level `AlwaysLinkAssembly` declaration is reused. Test-only step catalogs keep their explicit registration behavior; independently initialized test-stage metadata receives the linker marker.

## [4.0.2] - 2026-12-11

- The BootStep registration generator no longer automatically inserts the assembly attribute linker, avoiding duplicates when multiple RiseOn generators run in the same assembly.
- Consumers do not need to declare `AlwaysLinkAssembly`; remove any temporary consumer declaration after upgrading to this version.

## [4.0.1] - 2026-12-09

- The developer uses the Utils general control theme for all child controls in the simulated view, including the scroll bar when the content overflows.

## [4.0.0] - 2026-12-08

### Bug fixes

- Dev leaves the page with a profile added, deleted or renamed without Apply and receives confirmation. Apply keys and callers / Discard key edits. Discard restores applied names and members; The deleted profile returns to the default calendar, the profile's calendar remains intact. New profiles being referenced by default/scene must be unassigned before Discard; scripts and bindings are not edited.


### Change

- Dev uses Utils 6.0.0 to Preview/Refactor profile only analyzes related assembly, including conditional branches. Mapping remains the same when reloading the first scene and rejects conflicting mappings within the same session.

- Dev configures boot schedule according to Bootstrapper 4.0.0 profile; pack is declared by default via `CreateDefaults()` and keeps its own business configuration.
- The consumer receives a clear error when waiting before activating or when the profile turns off the step; RiseOn dependency matches the versions checked in the local sandbox.
- Dev uses default Auto (unassigned scene uses Default) or `BootSdk.Start(BootProfileId)`; Each app session has only one `BootRun`, the same profile returns that run, different profiles return errors.
- Editor has profile, scene GUID table, typed key generation, Preview/Refactor/Revert via CodeRename and validator for each profile.
- Build bake GUID to actual build index in the first scene version; source scene/settings are not edited. The generator maintains the SDK's singleton even when the facade returns the base BootStep type.

## [3.1.0] - 2026-12-07

### Change

- The author of the gameplay handover step uses `BootDeclaration.RequiresBlockingSteps()` so that the graph automatically waits for every step that is on and not in the background; Developers view Required dependencies on settings, edit dependency loops or handoff Background before running. The additional API does not change the existing contract step.

## [3.0.1] - 2026-12-07

### Fixed

- Developers who install Bootstrapper from the registry can import and use `BootLoading.prefab` in a clean Unity project; prefab keeps the last newline in correct YAML format.


## [3.0.0] - 2026-12-06

### Changed

- Developers only use `RiseOn.Scene.SceneSdk` for scene API and Boot Load/Activate pairs; Bootstrapper only coordinates and maintains the BootStep/BootDeclaration/BootContext/BootResult contract.
- Dev creates settings with a button at `Assets/RiseOn/Bootstrap/Resources/RiseOnBootstrapperSettings.asset`; The tool does not open the native save picker and does not move old assets.
- Dev builds Android/iOS/desktop/WebGL through the same validator configuration, no target blocking. Native decision dialog is still for Android/iOS; desktop/WebGL uses Decision View Prefab when it needs to ask the player.
- Dev installs Utils at least 5.1.1, matching version tested in the same batch.
- Dev runs sample loading and custom Decision View on Windows according to app theme, not calling bridge mobile. Author both view types override `ReadTheme()` to provide their own themes; `null` preserves the prefab interface on macOS/Linux/WebGL. Dev only reads `IsDark` when the view has a theme source; OS reading error is still reported.

### Breaking

- Dev removes `RiseOn.Bootstrap.SceneSdk`, installs Scene and uses `RiseOn.Scene.SceneSdk.Boot.Load` / `.Activate` for predecessor. Dev configures loading/destination/LoadingSceneBinding/BootLoadingExit in owner Scene on Bootstrapper page; No more scene settings, Loading View Prefab or Play from boot scene of Bootstrapper.
- Dev places the BootLoadingView prefab directly in the loading scene if progress is needed; Scene managing leaving loading. Developers use Unity's Play Mode Start Scene when they want to force play from loading.
- Dev moves old settings from `Assets/Resources/RiseOnBootstrapperSettings.asset` to standard path using Project window, keeping `.meta`; tool does not switch automatically. The pack author continues to use the original BootStep contract.

## [2.0.0] - 2026-12-05

### Changed

- Dev chooses Decision View Prefab to inherit BootDecisionView + UIDocument instead of type/factory catalog; The pack manages instances, separate PanelSettings, revisions and cancellations via the existing IBootDecisionWindow contract.
- Players continue to use the default native dialog. Editor uses UI Toolkit, according to the skin in use; remove the self-created EventSystem and Dark native preview saved on the device. Android dialog and loading sample according to light/dark OS.
- Dev chooses Loading View Prefab or keeps loading scene drawn using uGUI. Decision sorting order default 32760, loading 10000; Both can be edited in settings.

### Fixed

- iOS players receive the new revision dialog after UIKit closes the old dialog; Cancel the pending request or the old owner did not select an action and did not mistakenly close the new revision.
- Dev reads the Startup label with a shortened mark and full tooltip when the settings page is narrow; The scene/prefab picker and sorting order can still be edited.

### Upgrading from 1.x (breaking)

- Dev replaces the pure C# window class with a component that inherits BootDecisionView, holding ShowAsync(BootDecisionRequest, CancellationToken); add UIDocument/UXML/USS/PanelSettings on the enabled root prefab and assign Decision View Prefab in Project Settings > RiseOn > Bootstrapper. Leave blank to continue using Native. Old Field window and BootCatalog.RegisterWindow removed; generator does not register IBootDecisionWindow anymore.
- Dev converts private view theme to class boot-light/boot-dark or overrides ApplyTheme(bool), does not add Canvas/EventSystem to decision prefab. Theme Editor always follows the skin; The old EditorPrefs DarkDialogs key is no longer read.
- Dev checks Loading sorting order 10000 when there is a BootLoadingView in the scene. Only use one way: assign Loading View Prefab or place view in scene. Remove BootLoadingTheme if the private view has aesthetic colors. Package adds dependency module UI Toolkit and uses Utils 4.2.0 released on RiseOn registry.


## [1.0.0] - 2026-12-04

### Added

- Boot session by application, style step, graph, outcome, readiness, PlayerLoop, recovery and timeline.
- Generator registers directly, DLL analyzer and build/CI command checks source parity.
- Bootstrapper page, validator, step menu, Native dialog and Game view emulator.
- Loading prefab, scene/shader/Addressables step and harness test reuse for pack.

### Fixed

- The simulated Native window keeps input across error group revisions, cleans up input after the last window, and preserves the EventSystem owned by the scene.
- The prefab progress bar shows the correct amount of fill; Error group updates revision and recovery for all errors of the same root.
- Undo/Redo refreshes plan/validation; error button leads to field, asset or Build Profile; The report has a general timeline and details for each attempt.
- The test suite runs with both projects without settings and projects with settings; Avoid the wrong Reset callback when creating temporary settings.
