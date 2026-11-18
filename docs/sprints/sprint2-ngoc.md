# Sprint 2 – Ngoc's part (S2-03, S2-05, S2-08, S2-11, S2-13)

Branch `sprint-2-ngoc`. 217 MSTest tests, all passing (127 new since Sprint 1).

## What I built

| Issue | Delivered |
|---|---|
| S2-03 | `CerebralBloodFlowSensor` (bioimpedance index, draft limits warn &lt; 0.85 / alarm &lt; 0.70), `MotionSensor` (0 In bed, 1 Restless, 2 Bed exit; bed exit raises "Bed 3: bed exit detected"), `HandFunctionAssessor` (latest Box and Blocks score; a drop of more than 10 raises a Warning with both scores; `TestScheduleMinutes` 60–480; a reminder Warning when a test is due). Each has a looped CSV in `data/` and tests. |
| S2-05 | `data/devices.json` (13 devices) and `DeviceFactory`: the bus and clock are injected through the factory; an unknown type throws a clear error; all 13 types are registered and the 5 not merged yet are skipped with a warning. |
| S2-08 | `ControllableSensor` base (listens for its `ControlCommand`s, publishes rejections as "command rejected: …" Warnings). `SmartBed`: `HeadAngleDegrees` 0–45, an applied angle is published back as a `DeviceReading`. `AlarmSystem`: Acknowledge / Silence (2 min) / Escalate state machine, resumes a silenced alarm via `IClock`, every action published with the nurse id. |
| S2-11 | Overview: Brain Blood Flow, Motion (shown as a word) and Hand Function tiles with icon tiles and status pills; Silence and Escalate next to Acknowledge; escalated alarms highlighted in the banner and timeline; mode chip (Critical / Acute / Stable) with a confirmation step that publishes `ModeChangeMessage`. New Controls page: Smart Bed angle and hand-test schedule cards, placeholder cards for IV rate, O2 flow and room lights; risky changes open a Cancel / Confirm dialog showing "old → new"; rejected commands show inline and revert the card. ViewModel tests for all of it. |
| S2-13 | [Informal UX trial sheet](../ux/sprint2-informal-trial.md): three tasks and an observation table, results still to fill in. |

## Decisions

- **The AlertManager still classifies thresholds.** Brain blood flow and motion are rows in `DraftLimits`.
  `AlarmLimits` got an optional fixed `AlarmReason` so bed exit reads "Bed 3: bed exit detected" instead of "Motion 2 state, above 1.5".
- **Devices raise only what is not a threshold:** the hand-score drop (relative to the previous score), the test-due reminder and
  rejected commands. These are one-off *events*: the AlarmSystem clears them when they are acknowledged. Alarms from the AlertManager
  are *conditions*: they stay open after acknowledgement until the value is back to normal (as in Sprint 1).
- **Alarm actions are `ControlCommand`s to the AlarmSystem** (`Setting` = action, `NewValue` = alarm id). The AlarmSystem publishes the
  resulting `AlarmMessage` with `Source = "AlarmSystem"`; the AlertManager now accepts acknowledgements from it as well as from the dashboard.
- **State machine:** Acknowledge from Active / Silenced / Escalated; Silence from Active only; Escalate from Active / Silenced / Acknowledged.
  Anything else is rejected and published. `AlarmState` gained `Silenced` and `Escalated` (added at the end, so stored values do not change).
- **The banner** now shows any alarm that still needs action: escalated first, then active, then silenced; within those, most severe then newest.
- **AlarmSystem is a device without a CSV.** The class diagram has it under `SensorBase`; replaying a CSV made no sense for it, so it implements
  `IDevice` + `IControllable` directly and its timer tick ends expired silences.
- **SmartBed** reports the angle from its CSV (30°) until a nurse sets one, then reports the set angle.
- **Number formatting** in messages and limits is now `0.##` (was `0.#`) so 0.85 is not shown as 0.9.
- **Layout:** with six tiles, the Vital Signs card spans two columns (2 × 3 grid) and the Heart Rate Range card moved above the Alarm Timeline.
- **Icons:** the new tiles reuse existing icons (Trend, User, Ruler, Hourglass) rather than adding new Lucide paths.
- **Controls** start from each device's current setting. A rejected command reverts the card to the previous value, also when the rejection
  arrives after the UI has moved on (handlers are posted to the UI thread).

## Open questions for the team

1. **Draft values to confirm against the SRS:** brain blood flow limits (0.85 / 0.70), the default hand-test schedule (120 min), the 10-point
   drop threshold, and the "risky change" steps on the Controls page (bed ≥ 10°, hand schedule ≥ 120 min, IV and O2 always, lights never).
2. **Should Restless be a Warning?** It is Normal for now; only bed exit raises an alarm.
3. **Rejected commands appear in the alarm banner** as Warnings (they are `AlarmMessage`s). Is that wanted, or should they only show on the
   Controls page?
4. **"Bed 3"** is fixed in the bed-exit text and page headers because the demo has one patient. Do we need a patient → bed map?
5. **Teammates' controls:** the placeholder cards send `RateMlPerHour` (IV-01), `FlowLitresPerMinute` (O2-01) and `BrightnessPercent`
   (LIGHT-01). Please tell me your real setting names and ranges, or change the cards when you merge.
6. **Monitoring modes:** the mode selector only publishes `ModeChangeMessage`. When `IMonitoringMode` is merged, the AlertManager limits,
   the Heart Rate Range card and the read interval should follow the mode (TODO in `OverviewViewModel.RequestMode`).
7. **DeviceFactory TODOs:** each teammate adds one line to `DeviceFactory.Creators` and removes the type from `Pending` when their class is
   merged (Thermometer – Marcus S2-02; LocationTag, InfusionPump, OxygenValve, RoomLight).
8. **Shared Sprint 1 code I touched** (please check in review): `SensorBase` (`Bus`, `Clock`, `OnPublished` hook), `AlarmLimits.AlarmReason`,
   one line in `AlertManager` (reason + accepted sources), `AlarmState` (two new values), the number format in `Messages.cs`, and the
   two Sprint 1 acknowledge ViewModel tests (now via the AlarmSystem).
