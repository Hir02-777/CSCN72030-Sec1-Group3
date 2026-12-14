# Sprint 3 system test results

**Work item:** AB#44

The run used the monitoring-modes build at `9530643` on Windows x64 (.NET SDK 11.0.100, targeting .NET 8).

**Result:** 331 automated cases passed. A separate desktop run reproduced two gaps in scenario alarms.

## Test run

The solution restored from the local NuGet cache and built at the revision above. The desktop app opened a window titled **NeuroGuard Ward** and created its SQLite database. For the replay check, the app started with an empty database, ran in Critical mode for 12 seconds after the window opened, then closed normally.

The standard VSTest launcher timed out connecting to its test host on this machine before executing any tests. The 331 results below came from running the compiled MSTest methods locally in one process, including each data row and the class and test setup and cleanup methods. No cases failed or were skipped in that run. To repeat these cases with the standard runner, check out `9530643` in a separate clone and run `dotnet test NeuroGuard.sln` from the project root.

| Area | Check | Observed result |
|---|---|---|
| CSV looping | Follow IV-01 through the end of the shipped pump CSV. | The desktop session recorded 0% remaining and a stopped pump, followed by 100% and a running pump. The next readings followed the original sequence. |
| Controls | Apply a light change. Cancel, then confirm an IV rate change. Send an out-of-range setting. | The control tests verified that cancel kept the previous rate, confirm applied 75 mL/h, and rejection preserved the last accepted setting. All 27 cases in `PumpLightControlTests` passed. |
| Monitoring modes | Select Acute from the Overview menu. Confirm and cancel mode changes. Check cadence, heart-rate limits and reminders. | The headless menu test and all 10 cases in `MonitoringModeTests` passed. The three modes applied 1, 5 and 30 second intervals and 60, 120 and 480 minute reminders. |
| SQLite records | Check the five tables, action and mode records, batched writes and reopening the database. | All 13 logger cases and both telemetry persistence cases passed. After the desktop session closed, its database contained 155 readings from 12 devices, including temperature alarm records. |
| Scenarios | Exercise blood pressure, low oxygen, fall, bed exit, IV and location rules. Compare the rule-level tests against shipped CSV playback. | All 7 cases in `Sprint2ScenarioRulesTests` passed with injected events. Live playback recorded the IV and location conditions without raising the corresponding alarms. |

## Defects

### IV blockage and low volume produce telemetry without an alarm — fixed

**Fix.** `Sprint2ScenarioRules` now runs in the app and turns pump telemetry into separate IV volume and IV blockage readings. Covered by `LocationTimerAndScenarioWiringTests` with the shipped CSV.

1. Start the app with a fresh database in Critical mode and allow the shipped pump CSV to replay for at least one full cycle (8 seconds).
2. Close the app. In `Readings`, filter for `DeviceId = 'IV-01'`. Compare rows with `TextValue = 'Blocked'` or `SecondaryValue < 10` against `Alarms`.
3. In the recorded run there were 3 blocked readings and 7 readings below 10% remaining. No pump, IV-level or IV-blockage alarm appeared.

**Cause.** The pump reports flow as its main value, remaining percentage as its secondary value and blockage as text. The scenario tests explicitly report IV level and blockage to the rules. The desktop startup path does not make that connection.

**Proposed fix.** Connect pump telemetry to the low-volume and blockage rules, tracking each condition independently. Verify that the shipped CSV raises and clears each alarm and that the events reach SQLite without duplicates.

### Overdue location produces a reading without an alarm — fixed

**Fix.** `LOC-01` raises a Warning past 60 minutes in every mode until a treatment start is recorded (US-9). It has no Alarm level, as the SRS asks for a warning. Covered by `LocationTimerAndScenarioWiringTests`.

1. In the same replay, inspect `Readings` for `DeviceId = 'LOC-01'` and `Value > 60`.
2. Compare those readings with location events in `Alarms`. The run recorded two readings over 60 minutes and no location alarm.

**Cause.** The device publishes elapsed time as `LocationTag`. The isolated rules test uses `LocationMinutes` and supplies time thresholds directly. The running app's mode tables contain no location entry.

**Proposed fix.** Apply the agreed location thresholds to the shipped device type in each mode and verify the warning, alarm and return to normal when the CSV loops.
