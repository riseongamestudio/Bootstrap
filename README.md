# RiseOn Bootstrap

Typed application startup steps with dependencies, readable state, loading progress, and recovery decisions. Package `com.riseon.bootstrap`, namespace `RiseOn.Bootstrap`.

## Contents

- [Requirements](#requirements)
- [Installation](#installation)
- [Overview](#overview)
- [Quick start](#quick-start)
- [When a step fails](#when-a-step-fails)
- [Components](#components)
- [Change log](#change-log)
- [License](#license)

## Requirements

| Dependency | Installation | Purpose |
|---|---|---|
| Unity 6000.7.0f1 or newer | Unity Hub | Editor and builds |
| [Odin Inspector](https://odininspector.com) 4.1 | By hand from the Asset Store, before this package | Editor controls; every RiseOn package requires it |
| `com.riseon.core` | Automatic, RiseOn registry | Settings pages and shared utilities |
| `com.unity.modules.androidjni` | Automatic, built into Unity | Android native decision dialog |
| `com.unity.modules.imgui` | Automatic, built into Unity | Project Settings |
| `com.annulusgames.lit-motion` | Automatic, OpenUPM registry | Loading view motion |
| `com.cysharp.unitask` | Automatic, OpenUPM registry | Async API |
| `com.unity.modules.uielements` | Automatic, built into Unity | Decision views |
| `com.unity.ugui` | Automatic, built into Unity | Loading view |
| `com.unity.addressables` | Optional, add it yourself | Turns on the Addressables integration |

## Installation

Install Odin Inspector first. Then add this to `Packages/manifest.json`. Keep the registries and packages the project already has.

<!-- riseon:self-install -->
```json
{
  "scopedRegistries": [
    { "name": "RiseOn", "url": "https://upm.riseongamestudio.com", "scopes": ["com.riseon"] },
    { "name": "OpenUPM", "url": "https://package.openupm.com", "scopes": ["com.cysharp", "com.annulusgames"] }
  ],
  "dependencies": {
    "com.riseon.bootstrap": "8.0.0"
  }
}
```
<!-- /riseon:self-install -->

Git: in Package Manager, choose **Add package from git URL** and enter `https://github.com/riseongamestudio/Bootstrap.git`. Keep the registries above: the dependencies come from them.

Local: set the dependency to a `file:` path, `"com.riseon.bootstrap": "file:D:/path/to/Bootstrap"`. Keep the registries above: the dependencies come from them.

## Overview

Configure profiles at Project Settings > RiseOn > Bootstrap. `BootstrapSdk` owns the session, step graph, readiness, loading view, and recovery decisions across supported platforms; scene ownership remains with the scene package.

Catalog registration includes assemblies whose step types have no incoming scene reference. The generator supplies the assembly linker marker and reuses an existing declaration. Keep configured disabled rows: missing registrations remain profile errors.

## Quick start

Create Bootstrap settings, define profiles and steps, then activate one profile once. Use `declaration.Requires(...)` for dependencies and `BootstrapSdk.WhenReady()` for blocking readiness.

Headless setup exposes typed `bootstrap.settings.create` and `bootstrap.profiles.apply` through the Core AI CLI. See the [preview/apply contract](Editor/README.md#headless-ai-cli).

```csharp
using System.Threading;
using Cysharp.Threading.Tasks;
using RiseOn.Bootstrap;
using UnityEngine;

public sealed class GameStartStep : BootStep {
    public override BootStepSettings CreateDefaults() => new();

    public override void Declare(BootDeclaration declaration) => declaration.RequiresBlockingSteps();

    public override UniTask<BootResult> ExecuteAsync(BootContext context, CancellationToken token) {
        Debug.Log("The game is ready to start.");
        return UniTask.FromResult(BootResult.Succeeded());
    }

    // Add GameStartStep to a boot profile in Project Settings. Any code can wait for boot:
    public static async UniTask WaitAsync() => await BootstrapSdk.WhenReady();
}
```

## When a step fails

A step reports what went wrong. The game decides what happens next, per step and per profile, in Project Settings > RiseOn > Bootstrap.

| What happens | Default | What the game can change |
|---|---|---|
| A blocking step fails | The player gets Retry and Continue | **On failure**, **Recovery actions**, their texts, the title and the message |
| A background step fails | The game goes on; the error is logged | **On failure**: Ask the player |
| A step cannot run again in this session | The dialog leaves out Retry | The step's pack decides this |
| The player or the settings continue without a step | Its outcome stays Failed, or the pack uses its own fallback; steps that need it are skipped | Read `SomeSdk.Boot.Result` and choose what to show |
| A step never answers | Boot waits; the loading view shows the slow text | **Time limit**: past it, the step fails like any other |
| The step works again later, for example back online | Nothing runs by itself | Call `SomeSdk.Boot.RetryAsync()` |
| No recovery action fits the failure | The player gets Retry, or Continue when Retry is impossible; an error names the setting | **Recovery actions** |
| The profile is invalid | Boot does not run; `WhenReady` throws and the Console lists the errors | Fix the profile |

**On failure** has three modes. Automatic asks for a blocking step and continues for a background step. Ask the player always opens the dialog. Continue never does.

To decide by cause, assign a **Custom Decision View**. It gets the failure and returns one of the offered choices. It can show its own UI Toolkit layout, answer without showing anything, or pass the request to the native dialog:

```csharp
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using RiseOn.Bootstrap;

public sealed class GameBootDecisions : BootDecisionView {
    public override UniTask<BootAction> ShowAsync(BootDecisionRequest request, CancellationToken token) {
        var canContinue = request.Choices.Any(x => x.Action is BootAction.Continue);
        if (request.Failure.Domain == "Auth" && canContinue) return UniTask.FromResult(BootAction.Continue);
        return ShowNativeAsync(request, token);
    }
}
```

A game that started without a step can try it again at any time. Steps that were skipped because of it follow:

```csharp
var result = await SomeSdk.Boot.RetryAsync();
if (result.Outcome is BootOutcome.Failed) ShowOfflineBadge(result.Failure);
```

## Components

The child READMEs cover step declarations, the runner, loading view, common steps, generator, testing harness, and acceptance tools.

## Change log

See [CHANGELOG.md](CHANGELOG.md).

## License

MIT. See [LICENSE.md](LICENSE.md).
