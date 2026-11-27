# Sprint 2 — Rabeh: S2-01 SQLite logging

## Changes

I updated DatabaseLogger to save readings in batches of 25 instead of
writing each reading separately. 

Each batch saves the device information
and readings in one SQLite transaction. The batch size can be changed
through the constructor.

Flush() saves any readings waiting in the buffer. Dispose() also saves
them when the application closes normally.

There is no timed flush. An incomplete batch stays in memory until it
fills, Flush() is called, or the application closes normally. If the
application crashes, those pending readings can be lost.

Alarms, control commands and mode changes still save immediately.
The existing tables, WAL mode and parameterised SQL are unchanged.

If a batch fails, its transaction rolls back and the readings stay
buffered for another attempt. The message bus reports logging errors
through HandlerFailed. A shared lock protects the buffer and database
connection when several devices publish at once.

## Testing

Run the logger tests:

dotnet test --filter FullyQualifiedName~DatabaseLoggerTests

Run the full project tests:

dotnet test

The tests cover batch boundaries, partial batches, reopening the database,
immediate event logging, rollback and retry, repeated flushes, concurrent
publishers and invalid batch sizes.

Results: 13 logger test cases passed. The full project suite passed
224 tests with no failures.