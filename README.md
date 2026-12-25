# RiseOn Bootstrap

Typed application startup steps with dependencies, readable state, loading progress, and a place for each step to answer its own failure. Package `com.riseon.bootstrap`, namespace `RiseOn.Bootstrap`.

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
| `com.riseon.platform` | Automatic, RiseOn registry | The native popup of the ready-made failure options, and the light or dark theme |
| `com.unity.modules.imgui` | Automatic, built into Unity | Project Settings |
| `com.annulusgames.lit-motion` | Automatic, OpenUPM registry | Loading view motion |
| `com.cysharp.unitask` | Automatic, OpenUPM registry | Async API |
| `com.unity.ugui` | Automatic, built into Unity | Loading view |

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
    "com.riseon.bootstrap": "10.1.1"
  }
}
```
<!-- /riseon:self-install -->

Git: in Package Manager, choose **Add package from git URL** and enter `https://github.com/riseongamestudio/Bootstrap.git`. Keep the registries above: the dependencies come from them.

Local: set the dependency to a `file:` path, `"com.riseon.bootstrap": "file:D:/path/to/Bootstrap"`. Keep the registries above: the dependencies come from them.

## Overview

Configure profiles at Project Settings > RiseOn > Bootstrap. `BootstrapSdk` owns the session, step graph, readiness, and loading view across supported platforms; scene ownership remains with the scene package.

Catalog registration includes assemblies whose step types have no incoming scene reference. The generator supplies the assembly linker marker and reuses an existing declaration. Keep configured disabled rows: missing registrations remain profile errors.

## Quick start

Create Bootstrap settings, define profiles and steps, then activate one profile once. Use `declaration.Requires(...)` for dependencies and `BootstrapSdk.WhenReady()` for blocking readiness.

A step that finishes the work of another one declares `declaration.Extends(other)`. Every step that requires `other` then requires the extension too. An extension that is disabled, or that runs in the background of a blocking step, is left out.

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

Bootstrap only declares and runs steps. What a failure means belongs to the pack that owns the step: it handles the failure, popup included, and puts the choices it offers inside its step in Project Settings > RiseOn > Bootstrap.

| What happens | What Bootstrap does | Where to change it |
|---|---|---|
| A step returns a failure, throws, cancels itself, or passes its time limit | Logs the error and asks the step what to do. Steps that need it wait | The options inside the step |
| The step answers "retry" | Runs it again | |
| The step answers "continue" | The outcome is Failed, or the fallback result the pack gives. Steps that need a failed step are skipped | Read `SomeSdk.Boot.Result` and choose what to show |
| The step does not answer, for example while its popup is open | Waits. A blocking step holds the loading screen; a background step holds nothing | |
| Several steps fail together | Each handles its own failure at the same time; popups open over each other | |
| A step never finishes its work | Waits; the loading view shows the slow text | **Time limit** |
| The step works again later, for example back online | Nothing runs by itself | Call `SomeSdk.Boot.RetryAsync()` |
| The profile is invalid | Boot does not run; `WhenReady` throws and the Console lists the errors | Fix the profile |

Many packs use the ready-made options:

| On failure | Result |
|---|---|
| Continue | The game goes on without the step, also without internet |
| Ask Player | A native popup with Retry. **Continue From Attempt** adds Continue from that failed attempt on: 1 at once, 0 never. Without internet, Consent and Ads offer only Retry, so the player stays out until the internet is back. A step that cannot run again offers Continue only |
| Hold | The game stays on the loading screen |
| Custom | A class of the game decides |

For **Custom**, derive a class from `BootFailureHandler` and choose it in the step. It gets the failure and can show the game's own popup, answer by cause, or wait:

```csharp
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using RiseOn.Bootstrap;

[Serializable]
public sealed class RetryTwice : BootFailureHandler {
    public override async UniTask<BootBranch> HandleAsync(BootFailure failure, BootContext context, CancellationToken token) {
        if (!context.CanRetry || context.Attempt > 2) return BootBranch.Continue;
        await UniTask.Delay(TimeSpan.FromSeconds(2), cancellationToken: token);
        return BootBranch.Retry;
    }
}
```

The popup and the loading view show the texts of the settings page. For a game in several languages, translate them before the first scene loads:

```csharp
using System.Collections.Generic;
using RiseOn.Bootstrap;
using UnityEngine;

public static class BootTexts {
    private static readonly Dictionary<string, string> vietnamese = new() {
        ["Can't connect"] = "Không thể kết nối",
        ["Retry"] = "Thử lại"
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register() =>
        BootstrapSdk.Translate = text => Application.systemLanguage is SystemLanguage.Vietnamese ? vietnamese.GetValueOrDefault(text) : null;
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
