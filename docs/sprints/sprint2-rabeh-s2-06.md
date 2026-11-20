# Sprint 2 - Rabeh: S2-06 pump and room light controls

## Changes

Added command handling to `InfusionPump` through `ControllableSensor`.
Added `RoomLight`, registered it in `DeviceFactory` and included `room_light.csv`.
Both devices listen for commands sent to their own device id.

| Device | Setting | Range |
| --- | --- | --- |
| InfusionPump | RateMlPerHour | 0-250 mL/h |
| RoomLight | BrightnessPercent | 0-100% |

The ranges match the existing Controls page. The pump limit is for the
simulation. Zero stops the pump or turns the light off; decimals are accepted
using a dot as the decimal separator.

`ApplySetting()` returns true for a valid command and publishes the updated
reading immediately. Invalid values, including NaN and infinity, return false
and leave the previous setting unchanged. Unknown settings and direct calls
for a different device are also rejected. Rejections publish a Warning alarm
starting with `command rejected:` and include the nurse id. Bus commands for
other device ids are ignored.

Accepted settings override later CSV values and survive CSV looping. They reset
when a new device instance is created. Disposing a device stops its timer and
removes its command subscription.

## Pump behaviour

The pump follows its CSV rate until a command is accepted. Remaining volume and
blockage keep following the CSV after a command. A blocked or empty pump reports
zero actual flow, even with a positive requested rate. When the CSV shows
recovery, flow resumes at the requested rate.

`GetSettings()` returns the requested rate. Readings contain actual simulated
flow, remaining percentage and Running/Stopped/Blocked state. Before the first
CSV row, remaining volume is unknown (null). Replay still advances one row per
tick; it does not calculate fluid consumption from elapsed time.

## Controls page

The IV and light cards now use the devices' ids, limits and current settings.
IV changes require confirmation; light changes apply immediately. Rejected
commands show an inline error and revert the card.

Live readings update the displayed values without replacing an edit in progress.
Blocked or empty pump readings do not overwrite the requested-rate display with
zero actual flow. Oxygen remains a placeholder.

## Dependency

This branch builds on S2-04 commit `b0ae465`. Compare against
`feature/s2-04-pump-location` to review just S2-06, and merge S2-04 before merging
this work into main. The SQLite batching PR is separate; S2-06 does not change
the logger. The S2-04 notes were also shortened for readability.

## Testing

```sh
dotnet test --filter "FullyQualifiedName~PumpLightControlTests|FullyQualifiedName~RoomLightTests"
dotnet test
```

The full run passed 279 tests, including 35 new S2-06 cases, with no failures
or skips. The build reported no warnings. Tests cover valid and invalid values,
unchanged settings after rejection, command targeting, disposal, CSV playback,
pump blockage/recovery, factory creation and the Controls page workflow.

A manual visual check is still pending: open Controls, cancel and confirm an IV
rate change, then change light brightness. These interactions have automated
ViewModel tests, but no manual visual result has been recorded yet.
