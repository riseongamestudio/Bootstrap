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

- Unity 6000.7.0f1.
- Licensed [Odin Inspector](https://odininspector.com).
| Dependency | Exact version | Purpose |
|---|---|---|
| `com.riseon.core` | 8.0.19 | Shared Editor controls and runtime utilities |
| `com.unity.ugui` | 2.7.0 | Loading prefab and progress images |
| `com.annulusgames.lit-motion` | 2.0.2 | Loading-view motion |
| `com.unity.modules.androidjni` | 1.0.0 | Android native decision bridge |
| `com.unity.modules.imgui` | 1.0.0 | Project Settings authoring |
| `com.unity.modules.uielements` | 1.0.0 | Decision UIDocument views |

Addressables integration is optional and activates when `com.unity.addressables` 4.2.0 or newer is present. Bootstrap does not install Addressables. The licensed Odin Inspector plugin is required for Editor authoring.

## Installation

<!-- riseon:self-install -->
```json
{"dependencies":{"com.riseon.bootstrap":"6.0.12"}}
```
<!-- /riseon:self-install -->

Git: `https://github.com/riseongamestudio/Bootstrap.git`  
Local: `"com.riseon.bootstrap": "file:D:/path/to/Bootstrap"`.

## Overview

Configure profiles at Project Settings > RiseOn > Bootstrap. `BootstrapSdk` owns the session, step graph, readiness, loading view, and recovery decisions across supported platforms; scene ownership remains with the scene package.

Catalog registration includes assemblies whose step types have no incoming scene reference. The generator supplies the assembly linker marker and reuses an existing declaration. Keep configured disabled rows: missing registrations remain profile errors.

## Quick start

Create Bootstrap settings, define profiles and steps, then activate one profile once. Use `declaration.Requires(...)` for dependencies and `BootstrapSdk.WhenReady()` for blocking readiness.

Headless setup exposes typed `bootstrap.settings.create` and `bootstrap.profiles.apply` through the Core AI CLI. See the [preview/apply contract](Editor/README.md#headless-ai-cli).

## Components

The child READMEs cover step declarations, the runner, loading view, common steps, generator, testing harness, and acceptance tools.

## Change log

See [CHANGELOG.md](CHANGELOG.md).

## License

MIT. See [LICENSE.md](LICENSE.md).
