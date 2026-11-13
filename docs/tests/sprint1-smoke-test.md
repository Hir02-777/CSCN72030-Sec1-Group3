# Sprint 1 smoke test

Checks the first end-to-end slice:
**CSV → HeartRateMonitor → MessageBus → AlertManager / MainDashboard / DatabaseLogger (SQLite).**

## 1. Automated (no GUI)

```bash
dotnet test --filter FullyQualifiedName~Sprint1SmokeTests
```

`Sprint1SmokeTests` wires a real `MessageBus`, `HeartRateMonitor` (reading `data/heart_rate.csv`),
`AlertManager` and `DatabaseLogger` (temporary `.db` file), then calls `ReadNext()` until the first
Alarm-severity alarm.

Expected: the test passes, which means

- an `AlarmMessage` with `Severity = Alarm`, `State = Active` and a reason like `Heart rate 131 bpm, above 130` was published
- a dashboard acknowledgement (`Source = "MainDashboard"`, `NurseId = "N001"`) is recorded by the AlertManager
- `Readings` holds at least 25 rows, `Devices` holds `HR-01`, and `Alarms` holds the Active and the Acknowledged rows
- no bus handler threw

## 2. Manual (GUI)

```bash
dotnet run --project src/NeuroGuard.App
```

One reading per second. Timeline of `data/heart_rate.csv` (it loops after ~60 s):

| Time (s) | Heart rate | Tile status | Alarm bar |
|---|---|---|---|
| 0–14 | 72–85 | NORMAL (green) | "No active alarms" |
| ~8 | – | – | console: `HR-01: skipped malformed line 13 "7,bad-row" …` |
| 15–24 | 112–128 | WARNING (amber) | "WARNING: Heart rate 112 bpm, above 110" + Acknowledge |
| 25–34 | 131–140 | ALARM (red) | "ALARM: Heart rate 131 bpm, above 130" + Acknowledge |
| 35–44 | 104–75 | NORMAL | "No active alarms" |
| 45–49 | 52–45 | WARNING | "WARNING: Heart rate 49 bpm, below 50" |
| 50–54 | 42–36 | WARNING → ALARM at 39 | "ALARM: Heart rate 39 bpm, below 40" |
| 55–59 | 55–74 | NORMAL | "No active alarms" |

Click **Acknowledge** while an alarm shows: the tile reads `ALARM (acknowledged)`, the button
disappears, and the bar says "No unacknowledged alarms (1 acknowledged)" until the value returns
to normal.

Then check the database (written next to the exe):

```bash
sqlite3 src/NeuroGuard.App/bin/Debug/net8.0/neuroguard.db \
  "SELECT COUNT(*) FROM Readings; SELECT Timestamp, Severity, State, NurseId, Reason FROM Alarms;"
```

Expected: the readings count grows by one per second; `Alarms` shows Active → (Acknowledged) → Cleared rows.
