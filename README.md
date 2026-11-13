# NeuroGuard Ward

A C# SCADA/HMI prototype for a hospital stroke unit (CSCN72030, Conestoga College, Section 1, Group 3).

> Learning prototype using simulated CSV data – **not a medical device**.

Simulated bedside devices replay CSV files and publish readings on a shared **MessageBus**.
An **AlertManager** classifies them against alarm limits, the **MainDashboard** shows them, and a
**DatabaseLogger** writes every message to SQLite.

```
CSV → HeartRateMonitor / BloodPressureMonitor / PulseOximeter
        → MessageBus → AlertManager  (publishes AlarmMessage back on the bus)
                     → MainDashboard (tiles + alarm bar, publishes acknowledgements)
                     → DatabaseLogger (SQLite: neuroguard.db)
```

## Tech

- C# / .NET 8 (nullable enabled), MSTest
- GUI: **Avalonia UI 11** – runs on macOS and Windows (WinForms/WPF are Windows-only).
  MVVM with CommunityToolkit.Mvvm and compiled bindings; Inter font. All domain logic lives outside the
  GUI project so the UI framework can be swapped.
- Database: Microsoft.Data.Sqlite

## Getting started

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bash
dotnet build
dotnet test
dotnet run --project src/NeuroGuard.App
```

The app reads one line per second from each CSV in `data/` (copied next to the exe) and writes
`neuroguard.db` next to the exe (`src/NeuroGuard.App/bin/Debug/net8.0/`).
See [docs/tests/sprint1-smoke-test.md](docs/tests/sprint1-smoke-test.md) for what to expect on screen.

### Release builds (demo)

**Windows** – self-contained, no .NET install needed:

```bash
dotnet publish src/NeuroGuard.App -c Release -r win-x64 --self-contained true -o publish/win-x64
```

Copy `publish/win-x64` to the Windows PC and run `NeuroGuard.App.exe`. Windows warns about an unknown
publisher (the build is unsigned): choose "More info → Run anyway".

**macOS** – framework-dependent (needs the [.NET 8 runtime](https://dotnet.microsoft.com/download/dotnet/8.0)):

```bash
dotnet publish src/NeuroGuard.App -c Release -o publish/osx-fd
cd publish/osx-fd && dotnet NeuroGuard.App.dll
```

The self-contained `osx-arm64` build is currently killed by macOS at launch (see
[Sprint 1 notes](docs/sprints/sprint1.md#open-issues-for-sprint-2)), so use the build above.
In both cases `data/*.csv` ships next to the app and `neuroguard.db` is created there on first run.

## Project structure

| Path | Contents |
|---|---|
| `src/NeuroGuard.Core` | `IMessage`, `IMessageBus` + `MessageBus`, message records and enums, `IDevice`, `IControllable`, `IClock` |
| `src/NeuroGuard.Devices` | `SensorBase` (looped CSV replay) and the simulated monitors |
| `src/NeuroGuard.Monitoring` | `AlarmLimits`, `DraftLimits` table, `AlertManager` |
| `src/NeuroGuard.Data` | `DatabaseLogger` – the only class that touches SQLite |
| `src/NeuroGuard.App` | Avalonia MainDashboard: `ViewModels/`, `Views/`, `Controls/` (RangeBar, TrendChart), `Styles/` (Theme tokens, icons, control styles) and the composition root (`App.axaml.cs`) |
| `tests/NeuroGuard.Tests` | MSTest unit and integration tests |
| `data/` | Simulated CSV data |
| `docs/` | Sprint notes and test procedures |

## Workflow

Work happens on a sprint branch and reaches `main` via pull request. CI (`.github/workflows/ci.yml`)
runs restore, build and test on every push and pull request.
