# JexUtility (`com.jex.utility`)

Lean, zero-UI-dependency Unity 6 (`6000.0+`) core infrastructure built on standard .NET `Task`, Unity 6 `Awaitable`, and `Newtonsoft.Json`. Supports Enter Play Mode with Domain Reload disabled.

## Installation

### Requirements
- Unity `6000.0` or later
- `com.unity.nuget.newtonsoft-json` (`>= 3.2.2`, resolved automatically from the Unity Registry)

### Unity Package Manager (Git URL)
```json
{
  "dependencies": {
    "com.jex.utility": "https://github.com/lpsjor/JexUtility.git?path=Packages/com.jex.utility#v1.0.0"
  }
}
```

## When to Use What

| Need | Module / Type | Notes |
| --- | --- | --- |
| Leveled logging stripped in release builds | `Jex.Utility.Logging.JexLog` | Thread-safe; `Debug`/`Caller` stripped outside Editor & Development builds |
| Decoupled sync events (hot path, 0-alloc) | `JexEventBus` + `IJexSyncEvent` | Use `JexEventBus.Global` or scoped `new JexEventBus()` |
| Decoupled async hooks (transitions, I/O) | `JexEventBus` + `IJexAsyncEvent` | Awaits all subscribers concurrently; isolates exceptions |
| App pause / focus / quit state & events | `Jex.Utility.App.JexApp` | Auto-initialized on `BeforeSceneLoad`; publishes on `JexEventBus.Global` |
| Structured save files (typed DTO) | `Jex.Utility.Save.JexSaveManager` | Atomic `.tmp` -> `.json` writes with `.bak` auto-recovery |
| Flexible key-value save data | `Jex.Utility.Save.JexSaveBag` | Pure in-memory bag serialized as a flat JSON object via `JexSaveManager` |
| Async scene loading / unloading | `Jex.Utility.Scene.JexSceneManager` | Progress + async pre/post events on `JexEventBus.Global`; blocks re-entrancy |

## Layered Architecture

- **Layer 0 (`Logging`)**: No internal dependencies.
- **Layer 1 (`Messaging`, `App`)**: `Messaging` depends on `Logging`; `App` depends on `Messaging`.
- **Layer 2 (`Save`)**: Depends on `Logging`.
- **Layer 3 (`Scene`)**: Depends on `Logging` and `Messaging`.

## API Reference & Usage

### Logging (`Jex.Utility.Logging`)

```csharp
public enum JexLogLevel { Debug = 0, Warning = 1, Error = 2, Exception = 3, None = 4 }

JexLog.LogLevel                                                   // Volatile thread-safe get/set
JexLog.Debug(string tag, string message, Object context = null)   // [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
JexLog.Caller(Object context = null, ...)                         // [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
JexLog.Warning(string tag, string message, Object context = null)
JexLog.Error(string tag, string message, Object context = null)
JexLog.Exception(Exception exception, Object context = null)
```

```csharp
using Jex.Utility.Logging;

JexLog.LogLevel = JexLogLevel.Debug;
JexLog.Debug("Combat", "Hit registered", this);
JexLog.Caller(this);
JexLog.Warning("Inventory", "Slot full");
```

Default `LogLevel` is `JexLogLevel.Debug` in Editor / Development builds and `JexLogLevel.Error` in release builds (reset on `SubsystemRegistration`). All methods use `[HideInCallstack]`.

### Messaging (`Jex.Utility.Messaging`)

```csharp
public interface IJexEvent { }
public interface IJexSyncEvent : IJexEvent { }
public interface IJexAsyncEvent : IJexEvent { }

JexEventBus.Global                                                // Reset on SubsystemRegistration
bus.Subscribe<T>(Action<T> handler)                               // where T : struct, IJexSyncEvent
bus.Unsubscribe<T>(Action<T> handler)                             // where T : struct, IJexSyncEvent
bus.Publish<T>(T eventData)                                       // where T : struct, IJexSyncEvent
bus.SubscribeAsync<T>(Func<T, CancellationToken, Task> handler)   // where T : struct, IJexAsyncEvent
bus.UnsubscribeAsync<T>(Func<T, CancellationToken, Task> handler) // where T : struct, IJexAsyncEvent
bus.PublishAsync<T>(T eventData, CancellationToken ct = default)  // where T : struct, IJexAsyncEvent
bus.Clear()
bus.Dispose()
```

```csharp
using System.Threading;
using System.Threading.Tasks;
using Jex.Utility.Messaging;

public readonly struct PlayerDamagedEvent : IJexSyncEvent
{
    public readonly int Amount;
    public PlayerDamagedEvent(int amount) => Amount = amount;
}

public readonly struct FadeOutEvent : IJexAsyncEvent
{
    public readonly float Duration;
    public FadeOutEvent(float duration) => Duration = duration;
}

void OnEnable()
{
    JexEventBus.Global.Subscribe<PlayerDamagedEvent>(OnDamaged);
    JexEventBus.Global.SubscribeAsync<FadeOutEvent>(OnFadeOut);
}

void OnDisable()
{
    JexEventBus.Global.Unsubscribe<PlayerDamagedEvent>(OnDamaged);
    JexEventBus.Global.UnsubscribeAsync<FadeOutEvent>(OnFadeOut);
}

void OnDamaged(PlayerDamagedEvent evt) { }
Task OnFadeOut(FadeOutEvent evt, CancellationToken ct) => Task.CompletedTask;
```

Semantics:
- Sync and async channels are isolated even if a struct implements both `IJexSyncEvent` and `IJexAsyncEvent`.
- Steady-state `Subscribe` / `Unsubscribe` / `Publish` allocate nothing; `PublishAsync` returns `Task.CompletedTask` / `Task.FromCanceled` on synchronous fast paths and allocates standard `Task` state when handlers yield or attach external cancellation.
- Handlers added during dispatch run on subsequent publishes; handlers unsubscribed during dispatch are skipped immediately; re-entrant nested dispatches are safe.
- Subscriber exceptions are caught and logged via `JexLog.Exception` without stopping other handlers; `null` tasks returned by async handlers are skipped.
- Pre-dispatch and caller-token cancellations propagate `OperationCanceledException` without unobserved task exceptions.
- In the Editor, a destroyed `UnityEngine.Object` subscriber logs a warning and is skipped.

### App (`Jex.Utility.App`)

```csharp
JexApp.IsPaused    // bool (deduplicated)
JexApp.HasFocus    // bool (seeded from Application.isFocused on BeforeSceneLoad, deduplicated)
JexApp.IsQuitting  // bool (idempotent)
```

Published on `JexEventBus.Global` (all `IJexSyncEvent`):
- `JexAppPausedEvent(bool IsPaused)`
- `JexAppFocusChangedEvent(bool HasFocus)`
- `JexAppQuittingEvent`

No manual setup required; `JexApp` installs a private `[Preserve]` `HideFlags.HideInHierarchy` `DontDestroyOnLoad` host on `BeforeSceneLoad`.

### Save (`Jex.Utility.Save`)

```csharp
JexSaveManager.RootDirectory                                                // Default: <persistentDataPath>/JexSaves
JexSaveManager.Configure(string rootDirectory = null, JsonSerializerSettings jsonSettings = null)
Task<bool> JexSaveManager.SaveAsync<T>(string slotId, T data, CancellationToken ct = default)
Task<(bool Success, T Data)> JexSaveManager.LoadAsync<T>(string slotId, CancellationToken ct = default)
bool JexSaveManager.Exists(string slotId)
bool JexSaveManager.Delete(string slotId)

bag.Count                                                                   // int
bag.HasKey(string key)                                                      // bool
bag.GetKeys(List<string> destination)
bag.TryGet<T>(string key, out T value)                                      // bool
bag.Get<T>(string key, T defaultValue = default)                            // T
bag.Set<T>(string key, T value)                                             // bool
bag.Remove(string key)                                                      // bool
bag.Clear()
```

```csharp
using System.Threading.Tasks;
using Jex.Utility.Save;
using UnityEngine;

async Task SaveAndLoadExample()
{
    var bag = new JexSaveBag();
    bag.Set("gold", 500);
    bag.Set("spawn", new Vector3(1f, 2f, 3f));

    await JexSaveManager.SaveAsync("slot_01", bag);

    var (ok, loaded) = await JexSaveManager.LoadAsync<JexSaveBag>("slot_01");
    if (ok)
    {
        var gold = loaded.Get("gold", 0);
        var spawn = loaded.Get("spawn", Vector3.zero);
    }
}
```

Built-in Unity value-type JSON converters (including `Nullable<T>`): `Vector2`, `Vector3`, `Vector4`, `Quaternion`, `Color`, `Color32`.

### Scene (`Jex.Utility.Scene`)

```csharp
JexSceneManager.IsLoading                                                   // bool
Task<bool> JexSceneManager.LoadSceneAsync(
    string sceneName,
    bool isAdditive = false,
    bool setActive = false,
    bool unloadUnusedAssets = false,
    CancellationToken cancellationToken = default)
Task<bool> JexSceneManager.UnloadSceneAsync(
    string sceneName,
    bool unloadUnusedAssets = false,
    CancellationToken cancellationToken = default)
```

Published on `JexEventBus.Global`:
- `JexSceneWillLoadEvent(string SceneName, bool IsAdditive)` (`IJexAsyncEvent`)
- `JexSceneLoadProgressEvent(string SceneName, bool IsAdditive, float Progress)` (`IJexSyncEvent`, deduplicated, finishes at `1f`)
- `JexSceneLoadedEvent(string SceneName, bool IsAdditive)` (`IJexAsyncEvent`)
- `JexSceneWillUnloadEvent(string SceneName)` (`IJexAsyncEvent`)
- `JexSceneUnloadedEvent(string SceneName)` (`IJexAsyncEvent`)

```csharp
using System.Threading.Tasks;
using Jex.Utility.Scene;

async Task TransitionExample()
{
    var loaded = await JexSceneManager.LoadSceneAsync("Gameplay", isAdditive: false, unloadUnusedAssets: true);
}
```

## Rules & Constraints (For Humans & AI Agents)

- **Threading**: `JexLog` is thread-safe. `JexEventBus`, `JexApp`, `JexSceneManager`, and `JexSaveManager.Configure` are **main-thread-only**. Outside WebGL, `JexSaveManager.SaveAsync` / `LoadAsync` run file I/O on a background thread pool and return to the main thread before logging.
- **Unsubscribe discipline**: Always pair `JexEventBus.Global.Subscribe` / `SubscribeAsync` with `Unsubscribe` / `UnsubscribeAsync` in `OnDisable` or `OnDestroy`, or use a scoped `JexEventBus` disposed with its owner.
- **Save payloads & `slotId`**: Never pass `null` or `UnityEngine.Object` to `JexSaveManager` or `JexSaveBag` (use `bag.Remove(key)` instead of `bag.Set(key, null)`). `slotId` must be a trimmed filename without path separators, control characters, `.`, or `..`.
- **Save concurrency & security**: Saves are unencrypted UTF-8 JSON serialized through a single FIFO `SemaphoreSlim` lock. Custom `JsonConverter`s passed to `JexSaveManager.Configure` must be thread-safe when using `LoadAsync<T>` outside WebGL.
- **Corrupt-save recovery**: `JexSaveManager.LoadAsync<T>` automatically falls back to `<slotId>.json.bak` and atomically heals `<slotId>.json` in-lock when the primary file is missing or corrupt.
- **WebGL**: On WebGL builds (single-threaded), `JexSaveManager` executes file I/O synchronously without switching threads while holding the I/O lock.
- **Scene guards**: `LoadSceneAsync` and `UnloadSceneAsync` return `false` immediately if `IsLoading` is `true`; `UnloadSceneAsync` refuses to unload the last remaining loaded scene before emitting `JexSceneWillUnloadEvent`; `IsLoading` always resets in `finally`.
- **Conditional stripping**: Do not place side-effecting expressions inside `JexLog.Debug(...)` or `JexLog.Caller(...)` arguments; calls are stripped in non-development builds.
- **Verification scope**: EditMode tests verify logging, app state transitions, event dispatch, file storage/recovery, and scene pre-flight guards; live `SceneManager.LoadSceneAsync`/`UnloadSceneAsync` transitions and Play Mode host teardown require Play Mode verification.

### Using with AI Coding Agents
If your game project uses `AGENTS.md`, `CLAUDE.md`, or similar agent instructions, add one line so agents read this reference directly from the UPM cache:
```markdown
- Before using `Jex.Utility.*`, read `Library/PackageCache/com.jex.utility@*/README.md` for exact signatures, events, and threading rules.
```
