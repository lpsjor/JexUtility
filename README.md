# JexUtility

[![Unity 6000.0+](https://img.shields.io/badge/Unity-6000.0%2B-black?logo=unity)](https://unity.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE.md)
[![Dependencies: Newtonsoft.Json only](https://img.shields.io/badge/Dependencies-Newtonsoft.Json%20only-brightgreen)](#install)
[![Enter Play Mode: Domain Reload Safe](https://img.shields.io/badge/Domain%20Reload-Disabled%20Safe-informational)](Packages/com.jex.utility/README.md)

Small Unity 6 utilities for logging, typed messaging, app lifecycle, JSON saves, and scene loading.

## What's Included

| Module | Namespace | Key Guarantee |
| --- | --- | --- |
| **Logging** | `Jex.Utility.Logging` | Thread-safe `LogLevel` filtering, `[HideInCallstack]`, `[Conditional]` release stripping |
| **Messaging** | `Jex.Utility.Messaging` | 0-alloc sync `Publish`, isolated async `PublishAsync` (`Task`), re-entrant safe |
| **App** | `Jex.Utility.App` | Auto-installed pause, focus, and quit state & events on `JexEventBus.Global` |
| **Save** | `Jex.Utility.Save` | Atomic `.tmp` -> `.json` writes, `.bak` corrupt-save auto-recovery, Unity value-type converters, `JexSaveBag` |
| **Scene** | `Jex.Utility.Scene` | Async single/additive transitions (`Task<bool>`), progress & pre/post async hooks, re-entrancy guards |

## Why JexUtility

- **Built for Unity 6**: Standard .NET `Task` public API with Unity 6 `Awaitable` internally -- no third-party async library or DI container required.
- **Enter Play Mode ready**: Static state resets cleanly on `SubsystemRegistration` with Domain Reload disabled.
- **Crash-resilient saves**: Single FIFO I/O lock, flushed atomic file replacement, and automatic `.bak` healing when primary saves are corrupt or missing.
- **AI-agent ready**: Ships a complete, signature-exact reference and threading/constraints guide inside the UPM package (`Packages/com.jex.utility/README.md`).

## Install

### Requirements
- Unity `6000.0` or later
- `com.unity.nuget.newtonsoft-json` (`>= 3.2.2`, resolved automatically from the Unity Registry)

### Unity Package Manager (Git URL)
Add `com.jex.utility` in `Packages/manifest.json`:
```json
{
  "dependencies": {
    "com.jex.utility": "https://github.com/lpsjor/JexUtility.git?path=Packages/com.jex.utility#v1.0.0"
  }
}
```

## Documentation & AI Agents

- **Full API Reference, Event Catalog & Rules**: [Packages/com.jex.utility/README.md](Packages/com.jex.utility/README.md) (single source of truth shipped inside `Library/PackageCache/`, includes an `AGENTS.md` / `CLAUDE.md` one-liner).
- **Release History**: [Packages/com.jex.utility/CHANGELOG.md](Packages/com.jex.utility/CHANGELOG.md).

## Development

Open this repository directly in Unity Hub (`6000.3.29f1` or later). The UPM package lives at `Packages/com.jex.utility/` and is registered under `testables` in `Packages/manifest.json` so EditMode tests run directly in Unity Test Runner.

## License

MIT License. See [LICENSE.md](LICENSE.md).
