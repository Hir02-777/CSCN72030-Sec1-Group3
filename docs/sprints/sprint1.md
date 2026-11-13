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
| S1-06 | Avalonia MainDashboard: header, alarm bar with Acknowledge, one tile per device, footer |
| S1-07 | `DatabaseLogger`: 5 tables, WAL, parameterised inserts, ISO 8601 timestamps |
| S1-08 | GitHub Actions CI + PR template |
| S1-09 | No-GUI integration smoke test + [smoke-test guide](../tests/sprint1-smoke-test.md) |
| S1-11 | Stretch: `BloodPressureMonitor`, `PulseOximeter`, their CSVs and tiles |

74 MSTest tests, all passing.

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
- Alarm-bar selection (most severe, then newest unacknowledged alarm) lives in the window: it is display
  logic only.

## Open questions for the team

1. **Alarm limits are draft values** (`src/NeuroGuard.Monitoring/DraftLimits.cs`) – confirm against the SRS.
   Should diastolic pressure have its own limits?
2. The header mode ("Critical") and nurse id (`N001`) are hard-coded until Sprint 2 modes and login.
3. Should the AlertManager re-publish an `Acknowledged` message itself, or is logging the dashboard's
   acknowledgement enough?
4. Should the DB location be configurable (it is currently next to the exe)?
5. Do we want a retention/cleanup policy for `Readings` (one row per device per second)?
