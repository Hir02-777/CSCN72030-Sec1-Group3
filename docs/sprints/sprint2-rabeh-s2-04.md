# Sprint 2 - Rabeh: S2-04 pump and location telemetry

## Changes

Added `InfusionPump` and `LocationTag` and registered both in `DeviceFactory`.
They replay CSV rows using `SensorBase`, like the existing sensors.

The pump publishes its flow rate in mL/h, remaining percentage and state
(Running, Stopped or Blocked). The location tag publishes the location name
and minutes since the simulated stroke alert.

`DeviceReading.TextValue` holds the state or location name. Existing numeric
readings still use the same constructor. A parsing hook in `SensorBase` lets
these devices add text to each reading.

## Sample data

- `infusion_pump.csv`: seconds, rate_ml_per_hour, remaining_percent, blocked.
  Includes normal flow, less than 10% remaining, blockage, recovery and an empty pump.
- `location.csv`: seconds, location, elapsed_minutes.
  Includes CT scan, return to Room 3, and readings at 59, 60 and 61 minutes.

Each tick reads one row; the seconds column does not schedule playback.
Elapsed minutes come from the CSV, and reaching the end restarts the scenario.
Message timestamps use the injected clock. Location names cannot be empty or
contain commas with this CSV parser.

Malformed rows are skipped with a warning. This includes negative or non-finite
flow/time, percentages outside 0-100 and blockage flags other than 0 or 1.

S2-04 covers telemetry. Pump controls are part of S2-06, alarm rules belong to
S2-10 and dashboard tiles belong to S2-11. Readings use Normal status so the
central AlertManager can classify them.

## Database

The logger saves `TextValue` using a SQL parameter. Existing databases gain a
nullable column without losing old rows; older readings keep NULL text.
Reopening an upgraded database does not add the column again.

The S2-04 baseline does not include PR #4's batching changes. When combining
them, keep `TextValue` in the schema, migration and batched insert, then run
both sets of logger tests.

## Testing

```sh
dotnet test --filter "FullyQualifiedName~InfusionPumpTests|FullyQualifiedName~LocationTagTests|FullyQualifiedName~TelemetryPersistenceTests"
dotnet test
```

The S2-04 test run passed 27 new cases and 244 tests overall, with no failures
or skips. Those totals are for S2-04 before S2-06 and exclude PR #4's seven
batching cases. Tests cover device identity and units, sample scenarios,
invalid rows, recovery, CSV looping and database persistence/migration.
