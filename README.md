# NeuroGuard Ward

A C# SCADA/HMI prototype for a hospital stroke unit (CSCN72030, Conestoga College, Section 1, Group 3).

> Learning prototype using simulated CSV data – **not a medical device**.

Simulated bedside devices replay CSV files and publish readings on a shared **MessageBus**.
An **AlertManager** classifies them against alarm limits, the **MainDashboard** shows them, and a
**DatabaseLogger** writes every message to SQLite.

```
data/devices.json → DeviceFactory → devices (each replays its CSV)
        → MessageBus → AlertManager  (publishes AlarmMessage back on the bus)
                     → AlarmSystem   (acknowledge / silence / escalate)
                     → MainDashboard (Overview tiles + alarm bar, Controls page; publishes ControlCommand and ModeChangeMessage)
                     → DatabaseLogger (SQLite: neuroguard.db)
```

## Devices

All devices are listed in [`data/devices.json`](data/devices.json) and created by the `DeviceFactory`.
Entries of type `Bed` are the beds of the Ward page. A bed whose patient has devices is live; the others are demo beds that show
the fixed `mode` and `status` (`Normal`, `Warning`, `Alarm`) of their entry.
Types that are not merged yet are registered but skipped at start-up with a warning on the console.

| Id | Type | Class | Data | Unit | Control (allowed values) | Status |
|---|---|---|---|---|---|---|
| HR-01 | HeartRate | `HeartRateMonitor` | `heart_rate.csv` | bpm | – | Sprint 1 |
| BP-01 | BloodPressure | `BloodPressureMonitor` | `blood_pressure.csv` | mmHg | – | Sprint 1 |
| OX-01 | SpO2 | `PulseOximeter` | `spo2.csv` | % | – | Sprint 1 |
| CBF-01 | CerebralBloodFlow | `CerebralBloodFlowSensor` | `cerebral_blood_flow.csv` | index | – | Sprint 2 |
| MOT-01 | Motion | `MotionSensor` | `motion.csv` (0 In bed, 1 Restless, 2 Bed exit) | state | – | Sprint 2 |
| HFA-01 | HandFunction | `HandFunctionAssessor` | `hand_function.csv` | blocks/min | `TestScheduleMinutes` (60–480), `BoxAndBlocksScore` (0–150, entered on the Overview) | Sprint 2, Sprint 3 (US-10) |
| BED-01 | SmartBed | `SmartBed` | `smart_bed.csv` | ° | `HeadAngleDegrees` (0–45) | Sprint 2 |
| ALM-01 | AlarmSystem | `AlarmSystem` | – | – | `Acknowledge` / `Silence` (2 min) / `Escalate` | Sprint 2 |
| TEMP-01 | Thermometer | – | – | – | – | Pending (Marcus, S2-02) |
| LOC-01 | LocationTag | `LocationTag` | `location.csv` | min | `TreatmentStart` (Overview button, handled by the scenario rules) | Sprint 2 telemetry (S2-04), Sprint 3 timer (US-9) |
| IV-01 | InfusionPump | `InfusionPump` | `infusion_pump.csv` | mL/h | `RateMlPerHour` (0-250, simulated range) | Sprint 2 (S2-04, S2-06) |
| O2-01 | OxygenValve | – | – | – | placeholder card on Controls | Pending (teammate) |
| LIGHT-01 | RoomLight | `RoomLight` | `room_light.csv` | % | `BrightnessPercent` (0-100) | Sprint 2 (S2-06) |

Alarm limits for the vital signs are in `src/NeuroGuard.Monitoring/DraftLimits.cs` (draft values, team to confirm).
On Settings a nurse can change the limits of a vital for this patient (US-8): confirmed in a dialog, logged, and reset to the
mode's defaults when the monitoring mode changes.
`Sprint2ScenarioRules` adds the scenario limits in every mode: IV blocked (Alarm), IV volume left (Warning below 25 %,
Alarm below 10 %, draft) and the door-to-needle timer (Warning past 60 minutes since the stroke alert until a treatment
start is recorded). The timer is real elapsed time: `location.csv` lists the minutes since the stroke alert at which the
patient moves, and its first row (55) is how long ago the alert was when the app starts. Location changes are saved in the
`LocationChanges` table and listed on the Logs page under the type filter Locations (the page opens on the nurse actions).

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

The app creates the devices listed in `data/devices.json`, reads one line per second from each CSV in `data/`
(copied next to the exe) and writes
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
| `src/NeuroGuard.Devices` | `SensorBase` (looped CSV replay), `ControllableSensor`, the simulated devices, `AlarmSystem` and `DeviceFactory` |
| `src/NeuroGuard.Monitoring` | `AlarmLimits`, `DraftLimits` table, `AlertManager` |
| `src/NeuroGuard.Data` | `DatabaseLogger` – the only class that touches SQLite |
| `src/NeuroGuard.App` | Avalonia MainDashboard: `ViewModels/`, `Views/` (Ward, Overview, Controls, confirmation dialog), `Controls/` (RangeBar, TrendChart), `Styles/` (Theme tokens, icons, control styles) and the composition root (`App.axaml.cs`) |
| `tests/NeuroGuard.Tests` | MSTest unit and integration tests |
| `data/` | `devices.json` and the simulated CSV data |
| `docs/` | Sprint notes, test procedures and UX trials |

## Workflow

Work happens on a sprint branch and reaches `main` via pull request. CI (`.github/workflows/ci.yml`)
runs restore, build and test on every push and pull request.
