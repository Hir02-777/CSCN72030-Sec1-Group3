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

Start the app in one of these ways:

| Where | How |
|---|---|
| From source (any OS with the .NET 8 SDK) | `dotnet run --project src/NeuroGuard.App` |
| Windows release build (self-contained, no .NET needed) | `dotnet publish src/NeuroGuard.App -c Release -r win-x64 --self-contained true -o publish/win-x64`, then run `publish/win-x64/NeuroGuard.App.exe` (unsigned: "More info → Run anyway") |
| macOS release build (framework-dependent, needs the .NET 8 runtime) | `dotnet publish src/NeuroGuard.App -c Release -o publish/osx-fd`, then `cd publish/osx-fd && dotnet NeuroGuard.App.dll` |

Do not use the self-contained `osx-arm64` build for now: macOS kills it at launch (open issue for Sprint 2).

The window opens on **Overview** (Bed 3 · Patient P-003, mode chip "Critical", live clock). Each device
publishes one reading per second; the CSVs loop after 60 s. What to expect for heart rate
(`data/heart_rate.csv`); blood pressure and SpO2 follow a similar plan at about the same times:

| Time (s) | Heart rate | Vital Signs pill | Banner / Alarm Timeline |
|---|---|---|---|
| 0–14 | 72–85 | ✓ Normal (green) | no banner; timeline "No alarms – all values in range" |
| ~8 | – | – | console: `HR-01: skipped malformed line 13 "7,bad-row" …` |
| 15–24 | 112–128 | ⚠ Warning (amber) | amber banner "Heart rate 112 bpm, above 110" (or another device's warning) |
| 25–34 | 131–140 | ⓘ ALARM (red) | red banner "… above 130"; the warning entry turns grey ("Cleared"), a red "Active" entry appears |
| 35–44 | 104–75 | ✓ Normal | entry turns grey: "ALARM · Cleared" with a time range |
| 45–49 | 52–45 | ⚠ Warning | "Heart rate 49 bpm, below 50" |
| 50–54 | 42–36 | Warning → ALARM at 39 | "Heart rate 39 bpm, below 40" |
| 55–59 | 55–74 | ✓ Normal | no banner |

The banner always shows the most severe, then newest, **Active** alarm. Check also:

- **Acknowledge**: click it while the banner shows. The banner hides (or moves on to the next Active alarm),
  the timeline entry reads "ALARM · Acknowledged by N001", and the Vital Signs pill stays ALARM until the
  value is back in range.
- **Heart Rate Range card**: the marker moves along the gradient bar, and the text changes between
  "Within normal range", "Warning – above 110" and "ALARM – above 130".
- **Trend card**: three lines grow from the right edge and keep the last 60 readings.
- **Sidebar**: Alarms, Controls, Logs, Settings and Logout show "Coming in Sprint 2"; Overview returns.
- **Status is never colour only**: every pill, banner and timeline entry shows a word and an icon.

Then check the database (written next to the app: `src/NeuroGuard.App/bin/Debug/net8.0/` when run from
source, otherwise inside the `publish/…` folder):

```bash
sqlite3 src/NeuroGuard.App/bin/Debug/net8.0/neuroguard.db \
  "SELECT DeviceId, COUNT(*) FROM Readings GROUP BY DeviceId; SELECT Timestamp, Severity, State, NurseId, Reason FROM Alarms;"
```

Expected: about one reading per device per second; `Alarms` shows Active → (Acknowledged) → Cleared rows.
