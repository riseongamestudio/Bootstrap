# RiseOn Bootstrap

Typed application startup steps with dependencies, readable state, loading progress, and recovery decisions. Package `com.riseon.bootstrap`, namespace `RiseOn.Bootstrap`.

## Contents

- [Requirements](#requirements)
- [Installation](#installation)
- [Overview](#overview)
- [Quick start](#quick-start)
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
    "com.riseon.bootstrap": "6.0.12"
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

## Components

The child READMEs cover step declarations, the runner, loading view, common steps, generator, testing harness, and acceptance tools.

## Change log

See [CHANGELOG.md](CHANGELOG.md).

## License

MIT. See [LICENSE.md](LICENSE.md).
