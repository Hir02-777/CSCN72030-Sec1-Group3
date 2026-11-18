# Sprint 2 – informal UX trial (S2-13)

A short hallway test of the Sprint 2 dashboard with 1–2 classmates who have not used NeuroGuard before.
The goal is to see whether a first-time user can find and act on an alarm and change a device setting
without help. This is a learning exercise, not a formal usability study.

## Setup

- Build and start the app: `dotnet run --project src/NeuroGuard.App` (window at its default size).
- Start the trial about 40 seconds after launch, when the simulated Bed 3 data reaches the bed-exit segment
  (`data/motion.csv`, seconds 40–49). If you miss it, wait for the next loop (the CSVs repeat every 60 s).
- One person reads the tasks and keeps time; one person writes notes. Use a phone stopwatch.
- Do not explain the screen beforehand. Say: "Think aloud as you go. We are testing the app, not you."
- Only help if the participant is stuck for more than 60 seconds; count that as an error and note it.

## Tasks

Read each task out loud exactly as written.

| # | Task (read to the participant) | Done when |
|---|---|---|
| 1 | "Bed 3 has a problem. Find out what it is and let the system know you have seen it." | The participant presses **Acknowledge** on the "Bed 3: bed exit detected" alarm. |
| 2 | "The patient needs the head of the bed raised to 40 degrees. Do that." | On **Controls**, the Smart Bed card shows "Current: 40 °" after **Confirm** in the dialog. |
| 3 | "Set the hand-function test to run every 30 minutes, and tell me whether it worked." | The participant says the change was rejected and why (allowed range 60–480 minutes). |

What counts as an error: a wrong click that changes something (e.g. Escalate instead of Acknowledge,
Cancel instead of Confirm), opening the wrong page, or asking for help.

## Observation sheet

Copy one table per participant. Time is from the end of the task wording to "done" (or giving up).

**Participant A** – programme / year: ________  Date: ________

| Task | Time (s) | Errors | Comments (what they said, where they hesitated) |
|---|---|---|---|
| 1 – Acknowledge the bed-exit alarm | | | |
| 2 – Raise the bed to 40° | | | |
| 3 – Hand-test schedule 30 min | | | |

**Participant B** – programme / year: ________  Date: ________

| Task | Time (s) | Errors | Comments (what they said, where they hesitated) |
|---|---|---|---|
| 1 – Acknowledge the bed-exit alarm | | | |
| 2 – Raise the bed to 40° | | | |
| 3 – Hand-test schedule 30 min | | | |

## Questions after the tasks

1. What was the hardest part?
2. Was anything on the screen confusing or easy to miss?
3. Did the confirmation dialog help, or did it get in the way?
4. In task 3, how did you know whether the change worked?

| Question | Participant A | Participant B |
|---|---|---|
| 1 | | |
| 2 | | |
| 3 | | |
| 4 | | |

## Findings and follow-ups

_To fill in after the trial: the main problems seen, how many participants hit each one, and the issue
or change it leads to._

| Finding | Seen by | Follow-up |
|---|---|---|
| | | |
