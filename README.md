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

- Unity 6000.3.
- Licensed [Odin Inspector](https://odininspector.com).
- `com.riseon.core` 7.0.0, `com.unity.ugui` 2.0.0, LitMotion 2.0.2, and the Unity UI modules listed in `package.json`.

## Installation

<!-- riseon:self-install -->
```json
{"dependencies":{"com.riseon.bootstrap":"5.0.0"}}
```
<!-- /riseon:self-install -->

Git: `https://github.com/riseongamestudio/Bootstrap.git`  
Local: `"com.riseon.bootstrap": "file:D:/path/to/Bootstrap"`.

## Overview

Configure profiles at Project Settings > RiseOn > Bootstrap. `BootstrapSdk` owns the session, step graph, readiness, loading view, and recovery decisions across supported platforms; scene ownership remains with the scene package.

Catalog registration includes assemblies whose step types have no incoming scene reference. The generator supplies the assembly linker marker and reuses an existing declaration. Keep configured disabled rows: missing registrations remain profile errors.

## Quick start

Create Bootstrap settings, define profiles and steps, then activate one profile once. Use `declaration.Requires(...)` for dependencies and `BootstrapSdk.Completed` for blocking readiness.

## Components

The child READMEs cover step declarations, the runner, loading view, common steps, generator, testing harness, and acceptance tools.

## Change log

See [CHANGELOG.md](CHANGELOG.md).

## License

MIT. See [LICENSE.md](LICENSE.md).
