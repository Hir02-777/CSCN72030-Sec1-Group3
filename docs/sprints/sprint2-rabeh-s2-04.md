# Sprint 2 - Rabeh: S2-04 pump and location telemetry

## Changes

Added `InfusionPump` and `LocationTag` using the existing `SensorBase` CSV replay.
Both are registered in `DeviceFactory` and are no longer skipped at startup.
The shared reading message has an optional `TextValue` property; existing numeric
readings and constructors are unchanged. SensorBase has a parsing hook so each
device can add descriptive telemetry without sharing mutable parsing state.

| Device | CSV columns | Message fields |
| --- | --- | --- |
| InfusionPump | seconds,rate_ml_per_hour,remaining_percent,blocked | Value: mL/h; SecondaryValue: remaining percent; TextValue: Running, Stopped or Blocked |
| LocationTag | seconds,location,elapsed_minutes | Value: minutes since the simulated stroke alert; TextValue: location name |

The seconds column follows the existing CSV format; replay advances one row per
device tick, not according to that column. The sample accelerates the scenario for
demonstration. Elapsed minutes come from the CSV, not the computer's clock; EOF
restarts the simulated timeline. The message timestamp still uses the injected clock.
Location names must be nonempty and cannot contain commas in this simple CSV format.

The IV sample includes normal flow, less than 10% remaining, blockage, recovery and
an empty stopped pump. The location sample includes CT scan, return to Room 3 and
59, 60 and 61 elapsed minutes. Non-finite or negative flow/time, percentages outside
0-100, invalid blockage flags and malformed rows are skipped with a warning.

This issue implements telemetry. Pump commands belong to S2-06. Alarm rules belong
to S2-10, and dashboard tiles belong to S2-11. These devices publish Normal readings
for the central AlertManager to classify, following the existing project design.

## SQLite compatibility

The logger stores TextValue in a nullable Readings column using a parameter.
Existing databases gain this column without deleting old rows. Older readings keep
NULL text. Reopening an upgraded database does not add another column.

PR #4 changes the same logger for batching and is not part of this branch's baseline.
When integrating both changes, retain TextValue in the schema, migration and batched
insert, and run both sets of logger tests. No automatic merge is assumed.

## Verification

Run `dotnet test --filter "FullyQualifiedName~InfusionPumpTests|FullyQualifiedName~LocationTagTests|FullyQualifiedName~TelemetryPersistenceTests"`
for the new tests, then `dotnet test` for all regression tests.

Tests cover message identity/units, flow and remaining volume, explicit blockage,
location changes, elapsed-minute boundaries, rejected rows, recovery after bad input,
EOF looping, shipped configuration and persistence/migration of descriptive fields.

Local results: all 27 new test cases passed, and the full suite passed 244 tests
with no failures or skipped tests. This branch starts from current main; PR #4's
seven batching test cases are not in this baseline yet.
