# Changelog

All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0] - 2026-12-14

### Added
- `JexLog` (`Jex.Utility.Logging`): thread-safe log-level filtering, `[HideInCallstack]` forwarding, `Caller` diagnostics, and `[Conditional]` stripping in non-development builds.
- `JexEventBus` (`Jex.Utility.Messaging`): typed struct sync (`IJexSyncEvent`) and async (`IJexAsyncEvent`) pub/sub with re-entrant dispatch safety and exception isolation.
- `JexApp` (`Jex.Utility.App`): automatic application pause, focus, and quit lifecycle tracking publishing events to `JexEventBus.Global`.
- `JexSaveManager` and `JexSaveBag` (`Jex.Utility.Save`): async JSON file persistence with atomic `.tmp` -> `.json` writes, `.bak` corrupt-save recovery, FIFO I/O locking, and built-in Unity value-type JSON converters.
- `JexSceneManager` (`Jex.Utility.Scene`): async single/additive scene loading and unloading with progress, pre/post lifecycle events, and re-entrancy guards.
