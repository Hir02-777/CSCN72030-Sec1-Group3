# Sprint 1 – MessageBus + first end-to-end slice

**Goal (instructor requirement):** one working MessageBus used by every component, plus a first
end-to-end slice: CSV → HeartRateMonitor → MessageBus → AlertManager / MainDashboard / DatabaseLogger (SQLite).

## What was built

| Issue | Delivered |
|---|---|
| S1-01 | `IMessage`, `IMessageBus`, thread-safe `MessageBus` (handlers run outside the lock, base-type/interface subscriptions, failing handlers reported via `HandlerFailed`) |
| S1-02 | `DeviceReading`, `ControlCommand`, `AlarmMessage`, `ModeChangeMessage`; `DeviceStatus`, `AlarmSeverity`, `AlarmState` |
| S1-03 | `IDevice`, `IControllable` (interface only), `IClock`/`SystemClock`, `SensorBase` (looped CSV, skips bad lines with a warning, timer + `ChangeInterval`) |
| S1-04 | `HeartRateMonitor` + `data/heart_rate.csv` (60 rows, one deliberately malformed) |
| S1-05 | `AlarmLimits` (strict comparisons), `DraftLimits` table, `AlertManager` (Active / Cleared, no duplicates, dashboard acknowledgements) |
| S1-06 | Avalonia MainDashboard (MVVM): sidebar navigation with placeholder pages; Overview with header (mode chip, live clock), alarm banner + Acknowledge, Vital Signs, Heart Rate Range, Trend chart and Alarm Timeline cards; design tokens in `Styles/Theme.axaml` |
| S1-07 | `DatabaseLogger`: 5 tables, WAL, parameterised inserts, ISO 8601 timestamps |
| S1-08 | GitHub Actions CI + PR template |
| S1-09 | No-GUI integration smoke test + [smoke-test guide](../tests/sprint1-smoke-test.md) |
| S1-11 | Stretch: `BloodPressureMonitor`, `PulseOximeter`, their CSVs and tiles |

90 MSTest tests, all passing (including 16 ViewModel tests).

## Decisions

- **Avalonia UI 11** instead of WinForms/WPF so the app runs on macOS and Windows.
- **Devices never classify.** They publish `Status = Normal`; the AlertManager owns all limits.
- **Escalation** (e.g. warning → alarm, or high → low) publishes `Cleared` for the old alarm and a new
  `Active` alarm with a new `AlarmId`, so every row in `Alarms` has a clear lifecycle.
- **Acknowledged alarms** stay open (no re-raise) until the value returns to normal; the `Cleared`
  message keeps the acknowledging nurse id.
- The AlertManager only accepts acknowledgements with `Source = "MainDashboard"`, which also stops it
  reacting to its own messages.
- Reading timestamps come from `IClock` (wall-clock time); the CSV `seconds` column documents the plan
  but is not used for timing.
- The alarm text column is named `LimitText` because `LIMIT` is an SQL keyword.
- The logger writes synchronously on the publishing thread, guarded by a lock (fine at 3 readings/s).
- **Dashboard look** follows a reference health dashboard (layout, white cards, pastel icon tiles, Inter),
  under our own name and icon.
- **MVVM**: ViewModels get a `post` delegate (the UI dispatcher in the app, inline in tests), so they are
  unit-tested without a UI thread. Views hold no logic.
- **Contrast (WCAG AA)**: the status colours (#3DAA5C, #E5A400, #E5484D) are used for icons, bars and lines.
  Words on tinted backgrounds use darker text tokens (#1E7A3C, #8A5A00, #B42318, all ≥ 4.8:1), and the
  green button is #2B8048 (4.9:1 with white text).
- **Icons** are Lucide outlines (ISC licence), pre-widened into fill geometry so `PathIcon` can draw them.
- **Charts** (`RangeBar`, `TrendChart`) are small custom controls that draw in `Render`; no chart package.
- The banner shows the most severe, then newest, Active alarm; amber for warnings, red for alarms.

## Open questions for the team

1. **Alarm limits are draft values** (`src/NeuroGuard.Monitoring/DraftLimits.cs`) – confirm against the SRS.
   Should diastolic pressure have its own limits?
2. The header mode ("Critical"), patient line and nurse id (`N001`) are hard-coded until Sprint 2 modes and login.
3. Should the AlertManager re-publish an `Acknowledged` message itself, or is logging the dashboard's
   acknowledgement enough?
4. Should the DB location be configurable (it is currently next to the exe)?
5. Do we want a retention/cleanup policy for `Readings` (one row per device per second)?

## Open issues for Sprint 2

1. **Self-contained macOS build is killed at launch.** `dotnet publish -r osx-arm64 --self-contained true`
   builds, but macOS kills the app at launch (exit 137, before any app code runs), even after re-signing.
   Code signatures and architecture check out and nothing is quarantined, and a self-contained
   hello-world runs fine, so the cause is still unknown.
   **Workaround:** use the framework-dependent build (`dotnet publish src/NeuroGuard.App -c Release -o publish/osx-fd`,
   then `dotnet NeuroGuard.App.dll`), which needs the .NET 8 runtime. The Windows self-contained build is not affected.
   Next steps: try an `.app` bundle with a proper `Info.plist`, Developer ID signing and notarisation, and check the
   macOS crash and kernel logs on a clean machine.
