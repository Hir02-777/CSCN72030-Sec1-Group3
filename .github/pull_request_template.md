## What changed

<!-- Issue ids (e.g. S1-05) and a short summary. -->

## How to test

<!-- Commands to run and what to expect. -->

## Checklist

- [ ] `dotnet build` passes with no new warnings
- [ ] `dotnet test` passes, and new logic has tests
- [ ] Components talk only through the MessageBus (no direct references between devices, monitoring, data and UI)
- [ ] Only `DatabaseLogger` touches SQLite, with parameterised queries
- [ ] No logic in the GUI project beyond display and publishing user actions
- [ ] Public types have XML comments
- [ ] Docs updated (README / docs/) if behaviour or setup changed
- [ ] Commits follow `S<sprint>-<issue>: <what changed>`
