# F11 — Review ownership, time logging, bell events

| | |
|---|---|
| **Source** | User decisions 2026-11-23 (Take review; manual Work/Review time; more bell events). |
| **Status** | **Approved** 2026-11-25 (Gate A, with required edits applied). **Amendment A1 proposed 2026-11-26** (Gate 1b: Finish review, holder marks Done, Step off review) — awaiting sign-off. Gate 1 built on `feature/r3-review-logtime` (not merged); Gate 1b not built; M1c not generated. |
| **Decision record** | [ADR 0009](../adr/0009-review-ownership-and-time-logging.md), amended by [ADR 0010](../adr/0010-review-completion-and-holder-done.md) |
| **Amends** | F01 D5 (reviewer now owns leaving Review) · SPEC §10.1, COMING-SOON C1, round-2 B13 (reviewer field now allowed) · F06 D5 + event catalogue (3 new stored events) · F04 event list (5 new events) · `CLAUDE.md` scope ("one in-app notification") — proposed diff in "Follow-up doc changes". |
| **Depends on (all on main 060a8bd)** | F01 R2 holder-only Start/Submit (`ActorMustBeAssignee`) · Review/Done assignment lock (`Task.Assign.Locked`) · `AssignAnyone` · F02 cap via `Workflow:MaxInProgressPerAssignee` · `permissions[]` on login/refresh · F08 `DeactivatedAt` · `Workflow:TimeZone` · F09 Reports (read-only consumer). |

## Rules

**Review ownership**
- **R1 Take review.** `PUT /tasks/{id}/take-review` with `version`. Allowed iff: task exists (not soft-deleted) → version matches → `Status == Review` → `ReviewerId == null` → caller ≠ `AssigneeId`. Caller needs `ReviewTasks` (policy, 403). Effect, one `SaveChanges()`: `ReviewerId = caller`, `Version` bumped, `TaskHistory ReviewTaken`, `TaskNotification ReviewTaken` to the holder (R14).
- **R1a Finish review (A1).** `PUT /tasks/{id}/finish-review` with `version`. Allowed iff: task exists → version matches → `Status == Review` → `ReviewerId != null` → caller == `ReviewerId` → `ReviewCompletedAt == null`. Caller needs `ReviewTasks` (policy, 403). Effect, one `SaveChanges()`: `ReviewCompletedAt = now (UTC)`, `Version` bumped, `TaskHistory ReviewCompleted` (From null, To reviewer id), `TaskNotification ReviewCompleted` to the holder (R14). Status stays Review.
- **R2 Leaving Review (A1).** Declared in `TaskTransitions`, not in scattered checks:
  - `Review→InProgress` (send back): `ActorMustNotBeAssignee`, `ActorMustBeReviewer`. Reviewer only, before or after Finish. Codes `ReviewerRequired` / `ActorNotReviewer`.
  - `Review→Done` (mark Done): `ActorMustBeAssignee`, `RequiresReviewCompleted`; **no longer** `ActorMustNotBeAssignee`. Checks: `ReviewerId == null` → `Task.Move.ReviewerRequired`; `ReviewCompletedAt == null` → `Task.Move.ReviewNotFinished`; then the existing D11 block (`AssigneeRequired` / `ActorNotAssignee`). **The reviewer cannot mark Done**, and no role overrides this.
  - Move check order: NotFound → Conflict → SameStatus → InvalidTransition → ActorIsAssignee → (ActorMustBeReviewer) ReviewerRequired → ActorNotReviewer → (RequiresReviewCompleted) ReviewerRequired → ReviewNotFinished → (ActorMustBeAssignee) AssigneeRequired → ActorNotAssignee → capacity.
- **R3 Step off review (A1; was "Release review").** `PUT /tasks/{id}/step-off-review` with `version`, `reason?`. Check order: NotFound → Conflict → NotInReview → NoReviewer → NotPermitted (caller ≠ reviewer and lacks `AssignAnyone`) → AlreadyFinished (caller == reviewer and `ReviewCompletedAt != null`) → ReasonRequired (caller ≠ reviewer and blank reason). Effect: `ReviewerId = null`, `ReviewCompletedAt = null`, `Version` bumped, `TaskHistory ReviewSteppedOff` (int 10; From = old reviewer id, Reason). No stored notification (Q6). The task re-enters the queue. Manager/Admin stepping a reviewer off a **finished** review is allowed (it revokes the approval).
- **R4 Clearing.** Send back (`Review→InProgress`) and reopen (`Done→Review`) clear **both** `ReviewerId` and `ReviewCompletedAt`. Submit (`InProgress→Review`) leaves both null. `Review→Done` keeps both (they record who approved and when). No history row is written for implicit clears.
- **R5 Invariants.** (a) `ReviewerId != null ⇒ Status ∈ {Review, Done}`. (b) In `Review`, `ReviewerId != AssigneeId` (holder cannot take, and assignment is locked in Review/Done). Holder changes therefore never meet a reviewer: they happen only in Backlog/Todo/InProgress, where `ReviewerId` is null. (c) `ReviewCompletedAt != null ⇒ ReviewerId != null ∧ Status ∈ {Review, Done}`. Enforced in `TaskService`; no DB check constraint (ADR 0010).
- **R6 Deactivated users.** A reviewer deactivated **before** Finish blocks the task until a Manager/Admin steps them off (reason required). A reviewer deactivated **after** Finish blocks nothing: the holder can still mark Done, and the chip shows "Reviewed by {name} (deactivated)". A holder deactivated at Finish time gets no notification (R14); Finish still succeeds. A holder deactivated after Finish → nobody can mark Done (open question Q1; default: the reviewer sends back and a Manager reassigns). Deactivated users cannot log in, so they can neither take nor be notified. A deactivated reviewer still renders by name, with `isActive:false` from `GET /users`.
- **R7 Existing data (post-deploy, Gate 1+1b in one PR).**
  - Pre-F11 Review tasks: reviewer null, finished null → "Needs a reviewer", in the queue.
  - Pre-F11 Done tasks: reviewer null → unchanged; "approved by" falls back to `lastTransition.actor`.
  - Dev/test rows made by Gate 1 alone: Review with a reviewer set and finished null → "In review by {name}", and the reviewer must now Finish (they can no longer go straight to Done). Done with a reviewer set and finished null → unchanged; nothing reads finished on a Done task. No backfill.
- **R7a Review time after Finish.** R9 is unchanged: the finished reviewer is still the current reviewer (and an "ever reviewer"), so Review time can be logged after Finish.

**Time logging**
- **R8 Entry.** `kind` ∈ {Work, Review}; `minutes` integer 1..960 — the API carries **integer minutes only**, in requests and responses; how the client turns typed text into minutes is R8a and never reaches the server. `workedOn` local date (zone `Workflow:TimeZone`), with `workedOn ≤ today` (`FutureDate`), `workedOn ≥ today − 30` (`TooOld`), and `workedOn ≥` the task's created local date (`BeforeTaskCreated`); `note` optional, ≤ 500.
- **R8a Client duration input (client-only; no API change).** The Log time / Edit entry dialog has **one text input** (max 16 characters). Parse rule, `parseDurationInput(text, limits) → minutes | error`:
  1. `s = text.trim().toLowerCase()`, then every `,` → `.`. Empty → `Client.TimeEntry.Duration.Required`. Longer than 16 → `Unparseable`.
  2. First pattern that matches the whole string wins (`\s*` = optional whitespace):
     - **H-and-M:** `^(\d{1,3})\s*h\s*(\d{1,2})\s*m?$` → `h × 60 + m`. Requires `m ≤ 59`, otherwise `Unparseable`. (`1h30`, `1h30m`, `1h 30m`, `1H30`)
     - **Minutes:** `^(\d{1,4})\s*m$` → `n`. (`90m`, `45 M`)
     - **Decimal hours:** `^(\d{1,3})?(?:\.(\d{1,2}))?\s*(h?)$`, with at least one digit present → `hundredths = int × 100 + frac` (frac right-padded to 2 digits: `.5` → 50), `minutes = Math.round(hundredths × 60 / 100)` (half up). (`1.5`, `1.5h`, `.5`, `2`, `2h`, `1,5`)
     - Nothing matched → `Client.TimeEntry.Duration.Unparseable`. This includes negative numbers, decimal minutes (`1.5m`), three or more decimals (`1.555`), a repeated unit (`1h30h`) and words.
  3. Range: `limits.minMinutesPerEntry ≤ minutes ≤ limits.maxMinutesPerEntry` (1..960, from `GET …/time-summary` `limits`). Out of range → `Client.TimeEntry.Duration.BareHoursTooLarge` when the input was a bare whole number with no decimal and no unit (`90`, `17`); otherwise `Client.TimeEntry.Duration.OutOfRange` (`0`, `0m`, `16h1`, `961m`, `16.5`).
  - Display of any stored duration (entries, totals, history, live preview): `formatDuration(minutes)` = `{h}h {m}m`, omitting a zero part (`45m`, `2h`, `1h 30m`); totals of 0 → `0m`.
  - Edit pre-fill: `formatDuration(entry.minutes)`. The parser accepts every value it produces: `parseDurationInput(formatDuration(n)) === n` for every n in 1..960.
  - The four `Client.TimeEntry.Duration.*` keys are client-local. The server never sends them, and they are not added to `errorMessages.ts`'s server-code map. Copy: SPEC §12.1.
- **R9 Who may log.** Always for oneself; no on-behalf logging (Q1). **Work**: caller ∈ holders(task) = {current `AssigneeId`} ∪ {every `FromValue`/`ToValue` of the task's `AssigneeChanged` entries}, and `Status ≠ Backlog` (`TimeEntry.Create.NotHolder` / `StatusNotAllowed`). **Review**: caller ∈ reviewers(task) = {current `ReviewerId`} ∪ {every `ToValue` of its `ReviewTaken` entries} (`TimeEntry.Create.NotReviewer`), any status. Role is irrelevant.
- **R10 Daily cap.** The sum of a user's non-deleted entries for one `workedOn`, across all tasks and both kinds, is ≤ 960 (`DailyLimitExceeded`). This applies on create and on edit, excluding the edited row. It is guarded by bumping the owner's `Users.ConcurrencyStamp` in the same commit.
- **R11 Edit/delete.** Owner only (`NotOwner`), only while `now < CreatedAt + 7 days` (`EditWindowClosed`), with version check (`Conflict`). Editable: `minutes`, `workedOn`, `note`. `kind` is immutable (delete and re-log instead). Edits re-run R8 and R10. Delete is a soft delete.
- **R12 Audit.** Create, edit and delete each write a TaskHistory row in the same commit (create runs inside an explicit transaction because the entry id is identity-generated — ROADMAP R12 / Recipe 8). Value format: `"{entryId}|{userId}|{kind}|{minutes}|{workedOn:yyyy-MM-dd}"` (≤ 61 chars, fits `varchar(100)`). `TimeLogged`: From null, To value, Reason = note. `TimeEntryEdited`: From old, To new, Reason = new note. `TimeEntryDeleted`: From old, To null, Reason null.
- **R13 Display.** Entries of deactivated or soft-deleted users stay listed and counted. Names are resolved with `IgnoreQueryFilters()`; `isActive:false` when deactivated or deleted. Entries on a soft-deleted task are not reachable (task → `TaskNotFound`) but are kept.

**Bell**
- **R14 Stored events.** One row per event, written in the same commit as the state change. Never written when recipient == actor, or when the recipient is deactivated or soft-deleted.

| Event | Int | Written by | Recipient | Actor | Extra |
|---|---|---|---|---|---|
| ReturnedForRework | 1 | `TaskService.Move` Review→InProgress (unchanged) | holder | mover | — |
| Assigned | 2 | `TaskService.Assign` when the new assignee is non-null and ≠ the old one; `TaskService.Create` when `assigneeId` ≠ caller | new assignee | caller | — |
| Reopened | 3 | `TaskService.Reopen` | holder (`AssigneeId`) | caller | `reason` |
| ReviewTaken | 4 | `TaskService.TakeReview` | holder | new reviewer | — |
| ReviewCompleted | 5 | `TaskService.FinishReview` | holder | reviewer | — |

- **R15 ReviewRequested is derived, never stored.** Queue = `Status = Review ∧ ReviewerId IS NULL ∧ AssigneeId ≠ caller ∧ !IsDeleted`, empty when the caller lacks `ReviewTasks`. Fan-out 0, de-duplication by construction, auto-resolves on take, release (re-appears), leaving Review, and delete. **The badge counts unread stored notifications only** (Q4). The queue count is shown in the bell's pinned row. A finished review is never in the queue (its `ReviewerId` is set). Step off returns it to the queue as unfinished.
- **R16 Delivery.** Polling, unchanged: `refetchInterval: 30_000` on the list and on the unread count. The queue count is polled at the same interval under `['board','review-queue']`, so every existing `['board']` invalidation refreshes it. No SignalR push (ADR 0005 C2 stays deferred).

## Permissions matrix

| Action | Member | Manager | Admin | Notes |
|---|---|---|---|---|
| Take review (not holder) | ✓ | ✓ | ✓ | `ReviewTasks`; holder → `ActorIsAssignee` |
| Finish review | reviewer only | reviewer only | reviewer only | `ReviewTasks` + caller = reviewer |
| Send back for rework | reviewer only | reviewer only | reviewer only | before or after Finish |
| Mark Done (Review→Done) | holder, after Finish | holder, after Finish | holder, after Finish | `MoveTasks`; reviewer ✗; no override |
| Step off own review | ✓ before Finish; ✗ after (`AlreadyFinished`) | same | same | reason optional |
| Step someone else off | ✗ `NotPermitted` | ✓ reason required (finished or not) | ✓ reason required | `AssignAnyone` |
| See review queue | ✓ | ✓ | ✓ | `ReviewTasks` |
| Log Work time | if ever holder | if ever holder | if ever holder | not in Backlog |
| Log Review time | if ever reviewer | if ever reviewer | if ever reviewer | |
| Log on behalf of others | ✗ | ✗ | ✗ | Q1 |
| Edit/delete own entry ≤ 7 days | ✓ | ✓ | ✓ | |
| Edit/delete others' entries | ✗ | ✗ | ✗ | Q2 |
| View entries + totals | ✓ | ✓ | ✓ | `ViewTasks` |

### Per-actor flags (A1)

State × caller in Review. "Holder" is the assignee; "other" is a non-holder, non-reviewer with `ReviewTasks`.

| State | Caller | `allowedTransitions` | canTakeReview | canFinishReview | canStepOffReview |
|---|---|---|---|---|---|
| no reviewer | holder | [] | F | F | F |
| no reviewer | other / mgr | [] | T | F | F |
| in review | holder | [] | F | F | F |
| in review | reviewer | [InProgress] | F | T | T |
| in review | other Member | [] | F | F | F |
| in review | mgr/adm (not reviewer) | [] | F | F | T |
| finished | holder | [Done] | F | F | F |
| finished | reviewer | [InProgress] | F | F | F |
| finished | other Member | [] | F | F | F |
| finished | mgr/adm (not reviewer) | [] | F | F | T |
| Done | anyone | [Review] iff `ReopenTasks` (Reopen) | F | F | F |

## Endpoints

All responses use the house envelope. Business failures → 400 with `errorCode`; shape failures → `Request.Validation.Failed` with `validates[]`; 401/403 from the framework; `…Exception` → 500.

| # | Verb route | Policy | Request | Success |
|---|---|---|---|---|
| 1 | PUT `tasks/{id}/take-review` | `ReviewTasks` | body `{ version: Guid [Required] }` | `ResultRes<TaskDetailRes>` |
| 2 | PUT `tasks/{id}/step-off-review` (renamed from `release-review`, A1) | `ReviewTasks` | body `{ version [Required], reason: string? [MaxLength(500)] }` | `ResultRes<TaskDetailRes>` |
| 2a | PUT `tasks/{id}/finish-review` (A1) | `ReviewTasks` | body `{ version: Guid [Required] }` | `ResultRes<TaskDetailRes>` |
| 3 | PUT `tasks/{id}/status` (existing) | `MoveTasks` | unchanged | unchanged + R2 codes |
| 4 | GET `tasks` (existing) | `ViewTasks` | **+ `reviewQueue: bool?`** (true → R15 predicate; a `status` other than Review → empty page) · **+ `reviewerId: long? [Range(1,…)]`** | unchanged `PaginationResultRes<List<TaskSummaryRes>>`, same ordering (`ApplyColumnOrder`) |
| 5 | GET `tasks/{taskId}/time-entries` | `ViewTasks` | `start` [Range(1,…)] =1 · `length` [Range(1,100)] =20 | `PaginationResultRes<List<TimeEntryRes>>` ordered `workedOn desc, createdAt desc, id desc` |
| 6 | GET `tasks/{taskId}/time-summary` | `ViewTasks` | — | `ResultRes<TimeSummaryRes>` |
| 7 | POST `tasks/{taskId}/time-entries` | `ViewTasks` (+R9 in service) | `{ kind [Required][EnumDataType], minutes [Required][Range(1,960)], workedOn DateOnly [Required], note string? [MaxLength(500)] }` | `ResultRes<TimeEntryRes>` |
| 8 | PUT `tasks/{taskId}/time-entries/{id}` | `ViewTasks` | `{ minutes, workedOn, note?, version [Required] }` | `ResultRes<TimeEntryRes>` |
| 9 | DELETE `tasks/{taskId}/time-entries/{id}?version=` | `ViewTasks` | `version` [Required] | `ExecutionRes` |

Endpoints 1–4 live in `TasksController`/`TaskService`; 5–9 in a new `TimeEntriesController`/`ITimeEntryService` (one controller + service per feature). Notification endpoints are unchanged apart from additive response fields.

Endpoints 1–4 and all bell changes ship in **Gate 1**; endpoints 5–9 ship in **Gate 2** (see "Delivery gates").

### Shapes (additive)

```jsonc
// TaskSummaryRes / TaskDetailRes  (+3 fields, A1 adds 2 more)
"reviewer": { "id": 7, "userName": "member2" } | null,   // AssigneeRes shape; display name from GET /users, as for assignee
"reviewCompletedAt": "2026-11-26T03:12:00.000+00:00" | null,   // A1; set ⇒ reviewer set
"canTakeReview": true,       // Review ∧ no reviewer ∧ caller ≠ assignee ∧ ReviewTasks
"canFinishReview": false,    // Review ∧ caller = reviewer ∧ not finished ∧ ReviewTasks
"canStepOffReview": false,   // Review ∧ reviewer set ∧ ((caller = reviewer ∧ not finished) ∨ (caller ≠ reviewer ∧ AssignAnyone)); renamed from canReleaseReview
// "Mark Done" is offered iff allowedTransitions contains Done (holder, finished). No separate flag.
// allowedTransitions out of Review now only appear for caller == reviewer (not finished) or caller == holder (finished)

// NotificationRes (+1 field, +4 enum values)
"event": "ReturnedForRework" | "Assigned" | "Reopened" | "ReviewTaken" | "ReviewCompleted",
"reason": "Customer found a regression" | null           // Reopened only

// TimeEntryRes
{ "id": 41, "taskId": 12, "kind": "Work" | "Review", "minutes": 90, "workedOn": "2026-11-20",
  "note": "pairing with QA" | null,
  "user": { "id": 5, "userName": "member1", "displayName": "Lan" | null, "isActive": true },
  "createdAt": "…+00:00", "updatedAt": "…+00:00", "version": "guid",
  "canEdit": true, "canDelete": true }                 // owner ∧ within 7 days

// TimeSummaryRes
{ "taskId": 12, "workMinutes": 120, "reviewMinutes": 45, "totalMinutes": 165,
  "byUser": [ { "user": { …as above }, "workMinutes": 120, "reviewMinutes": 0 } ],  // ordered displayName ?? userName, then id
  "canLogWork": true, "canLogReview": false, "today": "2026-11-23",
  "limits": { "minMinutesPerEntry": 1, "maxMinutesPerEntry": 960, "maxMinutesPerDay": 960,
              "maxBackdateDays": 30, "editWindowDays": 7, "noteMaxLength": 500 } }
```

Successful finish-review response (A1): `{ success: true, errorCode: null, data: TaskDetailRes }` with `reviewCompletedAt` set, `canFinishReview:false`, and `allowedTransitions: [{ status: "InProgress", operation: "Move" }]` for the reviewer. Failure: HTTP 400 with `errorCode` from the list below; 401 when anonymous; 403 without `ReviewTasks`; 500 `Task.FinishReview.Exception`.

## Error codes

All 400 except `Exception` (500).

`TaskControllerMS`:
- **Move** adds `Task.Move.ReviewerRequired`, `Task.Move.ActorNotReviewer`, **`Task.Move.ReviewNotFinished`** (A1).
- `Task.TakeReview.{NotFound, Conflict, NotInReview, AlreadyTaken, ActorIsAssignee, Exception}`
- `Task.FinishReview.{NotFound, Conflict, NotInReview, NoReviewer, NotReviewer, AlreadyFinished, Exception}` (A1)
- `Task.StepOffReview.{NotFound, Conflict, NotInReview, NoReviewer, NotPermitted, AlreadyFinished, ReasonRequired, Exception}` (A1; replaces `Task.ReleaseReview.*`, unreleased so no client break)

Validation orders:
- Take review: NotFound → Conflict → NotInReview → AlreadyTaken → ActorIsAssignee.
- Finish review (A1): NotFound → Conflict → NotInReview → NoReviewer → NotReviewer → AlreadyFinished.
- Step off review (A1, renamed from Release review): NotFound → Conflict → NotInReview → NoReviewer → NotPermitted → AlreadyFinished → ReasonRequired.

`TimeEntryControllerMS` (new file `BE/TaskFlow.Common/Constants/Messages/TimeEntryControllerMS.cs`):
- `TimeEntry.GetList.{TaskNotFound, Exception}`
- `TimeEntry.GetSummary.{TaskNotFound, Exception}`
- `TimeEntry.Create.{TaskNotFound, StatusNotAllowed, NotHolder, NotReviewer, FutureDate, TooOld, BeforeTaskCreated, DailyLimitExceeded, Conflict, Exception}`, in that order.
- `TimeEntry.Update.{NotFound, Conflict, NotOwner, EditWindowClosed, FutureDate, TooOld, BeforeTaskCreated, DailyLimitExceeded, Exception}`
- `TimeEntry.Delete.{NotFound, Conflict, NotOwner, EditWindowClosed, Exception}`

`NotFound` also covers an entry whose `TaskId` ≠ the route `taskId`, a soft-deleted entry, and a soft-deleted task.

## History event shapes (`TaskHistoryEvent`, append-only)

| Event | Int | ActorUserId | FromValue | ToValue | Reason | Message (`TaskHistoryMessages`) |
|---|---|---|---|---|---|---|
| ReviewTaken | 9 | taker | null | reviewer id | null | `{actor} took the review` |
| ReviewSteppedOff | 10 (was `ReviewReleased`) | stepper | old reviewer id | null | optional (self) / required (other) | self (ActorUserId == parsed FromValue): `{actor} stepped off the review` · other: `{actor} stepped {reviewer} off the review: {reason}` · other, blank reason (not reachable via the API): `{actor} stepped {reviewer} off the review` |
| TimeLogged | 11 | owner | null | `id\|user\|kind\|min\|date` | note | `{actor} logged 1h 30m of work for 2026-11-20` (+ `: {note}`) |
| TimeEntryEdited | 12 | owner | old value | new value | new note | `{actor} changed a time entry from 1h 30m work on 2026-11-20 to 2h work on 2026-11-19` |
| TimeEntryDeleted | 13 | owner | old value | null | null | `{actor} deleted a time entry: 45m review on 2026-11-20` |
| ReviewCompleted | 14 (A1) | reviewer | null | reviewer id | null | `{actor} finished the review` |

Duration text: `{h}h {m}m`, omitting a zero part (`45m`, `2h`). Kind in lowercase ("work"/"review").

> **Names (A1).** `{actor}`, `{reviewer}` and assignee names are the person label: `DisplayName` trimmed when non-blank, else `UserName`. They are resolved in **one** batched `Users` lookup (`IgnoreQueryFilters`, `AsNoTracking`) covering the actor ids plus the ids in `AssigneeChanged` From/To, `ReviewTaken`/`ReviewCompleted` To, and `ReviewSteppedOff` From. No per-row query. Self vs other is decided by comparing **ids**, never names. A reviewer id that cannot be resolved renders as "an unknown user", never "Unassigned" (which is assignee-only). A deactivated reviewer renders by name with no suffix (history describes the past). `TaskHistoryRes.actorName` carries the same label as the message prefix (F04 T3 semantics change, announced here).

F09: `ReportCalculator` ignores all five new events (regression AC28).

## Delivery gates

| Gate | Backend | Migrations | Frontend (ships in the same PR as its backend gate) | ACs |
|---|---|---|---|---|
| **1 — Review + bell** | ReviewerId, take/release, Move/Reopen/Assign/Create changes, 3 stored events + `reason`, `reviewQueue`/`reviewerId` filters, history events 9–10 | M1a, M2 | Reviewer row, Take/Release, Approve/Send back gating, board card, My tasks sections, bell event text + pinned queue row | AC1–AC22 |
| **1b — Amendment A1** | `ReviewCompletedAt`, finish-review, Done rule (`RequiresReviewCompleted`), Step off rename + AlreadyFinished, `ReviewCompleted` history 14 + notification 5, history name fixes | M1c | Part A2: Finish/Step off/Mark Done buttons, chips, one-primary fix, bell text, `notificationText` move | AC34–AC51 |
| **2 — Time log** | `TimeEntries`, endpoints 5–9, history events 11–13 | M1b | Time log panel, Log time / Edit entry dialog, duration parsing (R8a) | AC23–AC33 |

Gate 1 must not merge to `main` without its frontend part. Two reasons: the current client renders every notification as "sent back for rework" (contradiction 4), and it has no Take review action, so nobody could approve anything. Gate 2 depends only on Gate 1: R9's "ever reviewer" reads `ReviewTaken` history rows. **Gate 1 and Gate 1b (with Parts A and A2) ship in one PR. Gate 1 alone must not merge.**

## Data model / migrations (`MyDbContext` only; all **Additive**; each needs its own apply approval)

Order: **M1a → M2 → M1c** (Gate 1 + 1b), then **M1b** (Gate 2). Each is generated only after the previous one has been reviewed.

**M1a `AddTaskReviewerAndNotificationReason`** (Gate 1)
- `Tasks.ReviewerId bigint NULL`, FK `FK_Tasks_Users_ReviewerId` → `Users(Id)` Restrict; EF FK index `IX_Tasks_ReviewerId` (serves `reviewerId=` and "Your reviews"). The queue uses the existing `IX_Tasks_IsDeleted_Status_Priority_DueDate`. Adding an FK makes MySQL rebuild `Tasks` (COPY) — seconds at board scale; back up first.
- `TaskNotifications.Reason varchar(500) NULL` (INSTANT).
- `Down()`: drop the `Reason` column; drop the FK, the index and the `ReviewerId` column.

**M2 `AddReviewTasksPermission`** (Gate 1): RoleClaims `InsertData`, ClaimType `RolePolicy`, ClaimValue `ReviewTasks`, same seed timestamps as `AddReportPermissions`:

| Id | RoleId | Why this id |
|---|---|---|
| **18** | 1 Admin | Admin list has 17 entries today (1–17) |
| **1017** | 3 Manager | Manager list has 16 entries (1001–1016) |
| **2006** | 4 Member | Member list has 5 entries (2001–2005) |

Achieved by appending `Permissions.Tasks.ReviewTasks` at the **end** of each `RolePolicies.*.AllowedPermissions` and adding it to `Permissions.All`. `Down()` deletes the 3 ids.

**Stop gate:** before generating M2, re-count the three lists and run `SELECT Id FROM RoleClaims WHERE Id IN (18,1017,2006)` on `mydb_test` (and, read-only, on `mydb` if the user permits). Any row present → stop.

**M1c `AddTaskReviewCompletedAt`** (Gate 1b, Additive, INSTANT on MySQL 8.4)
- `Tasks.ReviewCompletedAt datetime(6) NULL`. No index: nothing filters on it. The queue and "Your reviews" use `ReviewerId`.
- EF shape:
  Up:   `migrationBuilder.AddColumn<DateTimeOffset>(name: "ReviewCompletedAt", table: "Tasks", type: "datetime(6)", nullable: true);`
  Down: `migrationBuilder.DropColumn(name: "ReviewCompletedAt", table: "Tasks");`
- SQL: Up `ALTER TABLE \`Tasks\` ADD \`ReviewCompletedAt\` datetime(6) NULL;` · Down `ALTER TABLE \`Tasks\` DROP COLUMN \`ReviewCompletedAt\`;`
- Down loses finished state. Acceptable: the code it rolls back to (Gate 1) has none.
- **Why not amend M1a (option a, rejected):** it needs hand edits to M1a's `.cs` and `.Designer.cs`, **M2's `.Designer.cs`** (M2's target model includes `Tasks`) and `MyDbContextModelSnapshot.cs`, or else regenerating both M1a and M2 (M2's seed ids were hand-checked). Any database whose `__EFMigrationsHistory` already lists M1a would skip it and fail at runtime with "Unknown column 'ReviewCompletedAt'". That certainly includes `mydb_test`, and probably local `mydb`, because the Gate 1 live check ran the API with `AutoMigration=true`. Making option (a) safe means dropping `mydb_test` (destructive; approval needed), rolling `mydb` back to `AddReportPermissions` and re-applying, then re-verifying M2's ids. M1c needs none of this.

**M1b `AddTimeEntries`** (Gate 2)
- `TimeEntries`:

  | Column | Type | Null | Notes |
  |---|---|---|---|
  | Id | bigint | no | PK, identity |
  | TaskId | bigint | no | FK → Tasks, Restrict |
  | UserId | bigint | no | FK → Users, Restrict |
  | Kind | int | no | `TimeEntryKind` Work=1, Review=2 |
  | Minutes | int | no | `CK_TimeEntries_Minutes` `Minutes BETWEEN 1 AND 960` |
  | WorkedOn | date | no | local date in `Workflow:TimeZone` |
  | Note | varchar(500) | yes | |
  | Version | char(36) | no | `IsConcurrencyToken()` |
  | IsDeleted | tinyint(1) | no | default 0; `HasQueryFilter(!IsDeleted)` |
  | CreatedBy/At, UpdatedBy/At | BaseEntity | no | stamped by UnitOfWork |

  Indexes: `IX_TimeEntries_IsDeleted_TaskId_WorkedOn` (list + totals), `IX_TimeEntries_IsDeleted_UserId_WorkedOn` (daily cap, future Reports), plus EF's FK indexes `IX_TimeEntries_TaskId` and `IX_TimeEntries_UserId`. Registered in `MyDbContext.OnModelCreating`. `TaskFlow.DataAccess` keeps `Nullable` disabled (do not flip it).
- `Down()`: drop `TimeEntries`. M1a and M2 are untouched, so Gate 2 can be rolled back alone.

**Applying any of M1a, M2, M1b to any database needs the user's approval, once per migration.** That includes `mydb_test` via `dotnet test` and `mydb` via `AutoMigration`.

## Fixture and acceptance criteria

**Fixture F11.** Users: `m1`, `m2`, `m3` (Member), `mgr` (Manager), `adm` (Admin), `mx` (Member, deactivated after setup). `D` = today in `Asia/Ho_Chi_Minh` computed by the test through `DateTimeHelper.ToDateInZone` (there is no `TimeProvider`).
- Tasks seeded directly:
  - **T1** Review, assignee m1, reviewer null.
  - **T2** InProgress, assignee m1.
  - **T3** Review, assignee m2, reviewer mx (mx deactivated after setup).
  - **T4** Done, assignee m1, reviewer null (legacy).
  - **T5** Backlog, unassigned.
  - **T6** Done, assignee mgr, reviewer null.
- All tasks created at `D − 40`.

Review:
- **AC1** m2 takes T1 → 200; `reviewer.id = m2`; `version` changed; exactly 1 `ReviewTaken` history row (From null, To "m2"); exactly 1 `ReviewTaken` notification to m1 with actor m2.
- **AC2** m1 takes T1 (holder) → `Task.TakeReview.ActorIsAssignee`; nothing written.
- **AC3** mgr takes T1 after m2 → `AlreadyTaken` (fresh version) / `Conflict` (stale version).
- **AC4** take on T2 (InProgress) → `NotInReview`.
- **AC5** concurrency: m2 and m3 take T1 with the same version via `Task.WhenAll`, 10 rounds against real `mydb_test`. Each round: exactly one 200, the other `Task.TakeReview.Conflict` (never 500); DB `ReviewerId` = the winner; exactly one `ReviewTaken` history row and one notification.
- **AC6** T1 with no reviewer: m2 moves Review→Done → `Task.Move.ReviewerRequired`.
- **AC7** T1 reviewer m2: m3 moves →Done → `Task.Move.ActorNotReviewer`; mgr → `ActorNotReviewer` (no override); adm → `ActorNotReviewer`.
- **AC8** reviewer m2 → Done → 200; `ReviewerId` stays m2; `CompletedAt` set.
- **AC9** reviewer m2 sends T1 back → 200; `ReviewerId = null`; the `ReturnedForRework` notification is unchanged (F01 AC5).
- **AC10** m1 resubmits T1 → Review with `ReviewerId` null, and T1 is in m2's and m3's `reviewQueue`, not in m1's.
- **AC11** mgr reopens T4 (Done, legacy, assignee m1, reviewer null) with reason "regression" → 200; T4 is in Review with `ReviewerId` null; one `Reopened` history row (Reason "regression"); exactly one `Reopened` notification, recipient m1, actor mgr, `reason = "regression"`.
- **AC11a** mgr reopens T6 (Done, assignee mgr — the Manager is the holder) with reason "recheck" → 200; one `Reopened` history row; **no** `TaskNotifications` row is written (recipient == actor, R14). The notification count before and after is equal.
- **AC11b** (R4 clearing) T1 taken by m2 and approved by m2 (T1 Done, `ReviewerId` = m2); mgr reopens T1 with reason "missed case" → 200; T1 is in Review with `ReviewerId` null; T1 is back in m2's and m3's `reviewQueue`; one `Reopened` notification to m1 with `reason = "missed case"`.
- **AC12** release: m2 (reviewer) releases T1 without a reason → 200; `ReviewReleased` (From "m2", Reason null); T1 is back in the queue. m3 releases → `NotPermitted`. mgr releases m2's review without a reason → `ReasonRequired`; with a reason → 200, Reason stored.
- **AC13** deactivated reviewer. Start: T3 Review, assignee m2, reviewer mx; mx deactivated after setup. Each step uses T3's current `version`.
  1. `GET /tasks/{T3}` → `reviewer.id` = mx. `GET /users` → mx has `isActive:false`.
  2. m1 moves T3 → Done → `Task.Move.ActorNotReviewer`. T3's status, `ReviewerId` and `version` are unchanged.
  3. mgr releases T3 with no reason → `Task.ReleaseReview.ReasonRequired`. `ReviewerId` is still mx.
  4. mgr releases T3 with reason "mx left" → 200. `ReviewerId` null; one `ReviewReleased` history row (Actor mgr, From mx's id, To null, Reason "mx left"); no notification row written.
  5. m2 (the holder) takes T3 → `Task.TakeReview.ActorIsAssignee`; nothing written.
  6. m1 takes T3 → 200. `reviewer.id` = m1; one `ReviewTaken` history row (To m1's id); one `ReviewTaken` notification, recipient m2, actor m1.
- **AC14** `allowedTransitions` from Review: caller = reviewer → [Done, InProgress]; caller = holder → []; another user → [] with `canTakeReview` true iff no reviewer.
- **AC15** permissions: anonymous → 401 on endpoints 1, 2, 5–9; a token without `ReviewTasks` (crafted test role) → 403 on take/release; after M2, login and refresh `permissions[]` contain `ReviewTasks` for all three roles; seed ids 18/1017/2006 exist with the right RoleId.

Bell:
- **AC16** `Assigned` events. Each step uses the task's current `version`.
  1. mgr assigns T2 (InProgress, assignee m1) to m3 (m3 holds no InProgress task, so capacity allows it) → 200. Exactly one new `Assigned` notification: recipient m3, actor mgr, task T2. m1 receives none.
  2. m1 assigns T5 (Backlog, unassigned) to m1 (self) → 200. No notification row is written (recipient == actor).
  3. mgr creates a task with `assigneeId` = m2 → 200. Exactly one `Assigned` notification: recipient m2, actor mgr, task = the new task.
  4. mgr creates a task with `assigneeId` = mgr → 200. No notification row is written.
- **AC17** Assign to the current assignee (no-op) → no notification.
- **AC18** recipient deactivated (holder of a Done task deactivated, then reopened) → no row written; the reopen still succeeds.
- **AC19** every new notification is in the same commit: force a history FK failure (precedent `Move_RealDatabaseFailure…`) → no notification row, no task change.
- **AC20** `GET /tasks?reviewQueue=true&start=1&length=1` → `pagination.totalItems` = number of unreviewed Review tasks not held by the caller (hand count from the fixture: for m3 → T1 = 1; for m2 → T1 = 1, not T3, which has a reviewer). Without `ReviewTasks` → totalItems 0. `reviewQueue=true&status=Todo` → empty.
- **AC21** `GET /tasks?status=Review&reviewerId={m2}` → exactly the Review tasks m2 reviews.
- **AC22** legacy `ReturnedForRework` rows with `reason` null still render (F06 AC8 unchanged).

Time:
- **AC23** m1 logs Work 90 min on `D` on T2 → 200; history `TimeLogged` To = `"{id}|{m1}|Work|90|{D}"`, Reason = note.
- **AC24** limits: minutes 0 / 961 / missing → `Request.Validation.Failed`; note 501 chars → validation; `D+1` → `FutureDate`; `D−30` → 200; `D−31` → `TooOld`; a task created at `D−5` with `workedOn D−6` → `BeforeTaskCreated`.
- **AC25** eligibility: m2 logs Work on T2 → `NotHolder`; after mgr reassigns T2 m1→m2, **m1 can still log Work** (ever-holder) and m2 can; Work on T5 (Backlog) → `StatusNotAllowed`; m3 logs Review on T1 before taking → `NotReviewer`; after taking, sending back and the reviewer being cleared → still 200 (ever-reviewer).
- **AC26** daily cap: m1 has 900 min on `D` across T1/T2; +61 → `DailyLimitExceeded`; +60 → 200 (sum 960). Edit an existing 60 → 120 on `D` with 960 already → `DailyLimitExceeded`; edit 60 → 30 → 200 (the edited row is excluded from the sum).
- **AC27** concurrent cap: m1 at 0 on `D`; two POSTs of 500 each via `Task.WhenAll`, 10 rounds, with a reset between rounds. Each round: exactly one 200, the other `DailyLimitExceeded` or `TimeEntry.Create.Conflict` (never 500); DB sum ≤ 960.
- **AC28** F09 regression: the F09 fixture plus `ReviewTaken`/`ReviewReleased`/`TimeLogged` rows on T1/T2 → every scorecard field identical to F09 AC1–AC8 values.
- **AC29** edit/delete: m2 edits m1's entry → `NotOwner`; an entry with `CreatedAt` seeded to now − 7 days − 1 min → `EditWindowClosed` for edit and delete; two concurrent edits with the same version → one 200, one `Conflict`; delete → soft (`IsDeleted = 1`), no longer listed or summed, `TimeEntryDeleted` row with From = old value.
- **AC30** totals (hand-computed). On T2: m1 Work 90 (`D`), m1 Work 30 (`D−1`), m2 Review 45 (`D`), m2 Review 60 then deleted → `workMinutes 120`, `reviewMinutes 45`, `totalMinutes 165`, `byUser` = [m1 {120, 0}, m2 {0, 45}] (ordered by display name). If m2 is then deactivated, the numbers are unchanged and m2 shows `isActive:false`.
- **AC31** soft-deleted task → list/summary/create return `TaskNotFound`; its entries remain in the DB.
- **AC32** read-only proof: GET list/summary change no row counts.
- **AC33** client duration parsing (Vitest, `parseDurationInput` with limits 1/960). Accepted → minutes: `1.5`→90 · `1,5`→90 · `1.5h`→90 · ` 1H30 `→90 · `1h30m`→90 · `1h 30m`→90 · `90m`→90 · `90 M`→90 · `.5`→30 · `1h`→60 · `2`→120 · `2h`→120 · `45m`→45 · `0.01`→1 · `1.01`→61 · `16h`→960 · `960m`→960. `Required`: `` · `   `. `Unparseable`: `abc` · `1h75` · `1.555` · `1.5m` · `1h30h` · `-1` · `h` · a 17-character string. `OutOfRange`: `0` · `0m` · `16h1` · `961m` · `16.5`. `BareHoursTooLarge`: `17` · `90`. Round trip: for every n in 1..960, `parseDurationInput(formatDuration(n)) === n`. The submitted request body carries `minutes` as an integer (the dialog test asserts `minutes: 90` for input `1h30`).

### Fixture additions for A1

Set display names so name assertions are meaningful: m2 `DisplayName = "Lan Tran"`, mgr `"Huy Truong"`, mx `"Max Le"`, m1 `DisplayName = "   "` (blank, so its userName shows), m3 null. Each AC builds its Review state through HTTP from T1 (take → finish) unless stated otherwise. "Nothing written" means the counts of TaskHistories and TaskNotifications and the task's `version` are unchanged.

### Acceptance criteria A1 (append after AC33)

Review completion (A1):
- **AC34** m2 takes T1, then m2 finishes → 200: Status Review, `reviewer.id` m2, `reviewCompletedAt` set, `version` changed; exactly 1 `ReviewCompleted` history row (Actor m2, From null, To m2's id, Reason null); exactly 1 `ReviewCompleted` notification (recipient m1, `ActorUserId` NotNull and = m2). The response for m2 has `canFinishReview:false`, `canStepOffReview:false`, `allowedTransitions` = [InProgress].
- **AC35** Finish refusals, each writing nothing: T1 with no reviewer, m3 → `NoReviewer`; after m2 takes: m3 → `NotReviewer`, mgr → `NotReviewer`, adm → `NotReviewer`; T2 (InProgress) → `NotInReview`; id 999999 → `NotFound`; m2 with a stale version → `Conflict`; m2 again after finishing, with a fresh version → `AlreadyFinished`; a token without `ReviewTasks` → 403; anonymous → 401.
- **AC36** Done rule. T1 in review by m2, not finished: m1 → Done → `ReviewNotFinished`; m2 → `ReviewNotFinished`; mgr → `ReviewNotFinished`. After m2 finishes: m2 → Done → `ActorNotAssignee`; mgr → `ActorNotAssignee`; adm → `ActorNotAssignee`; m3 → `ActorNotAssignee`; m1 → Done → 200: Status Done, `ReviewerId` m2, `ReviewCompletedAt` unchanged, `CompletedAt` set, 1 `StatusChanged` (Actor m1, Review→Done), no new notification. Each refusal writes nothing.
- **AC37** Send back after Finish: m2 sends a finished T1 back → 200; `ReviewerId` null, `ReviewCompletedAt` null; exactly 1 `ReturnedForRework` to m1. m1 resubmits → Review, reviewer null, finished null; T1 is in m2's and m3's queue and not in m1's.
- **AC38** Step off. (1) T1 in review by m2, not finished: m2 steps off with no reason → 200; reviewer and finished null; 1 `ReviewSteppedOff` (From m2's id, Reason null); no notification; back in the queue. (2) m2 retakes and finishes, then steps off → `AlreadyFinished`, nothing written. (3) m3 → `NotPermitted`. (4) mgr with no reason → `ReasonRequired`. (5) mgr with "wrong approval" → 200; reviewer null, finished null; 1 `ReviewSteppedOff` (Actor mgr, From m2's id, Reason "wrong approval"); no notification; T1 is in m3's queue.
- **AC39** Reopen clears both: T1 finished, then Done by m1; mgr reopens with "missed case" → Review, `ReviewerId` null, `ReviewCompletedAt` null, in the queue; 1 `Reopened` notification to m1 (`ActorUserId` = mgr).
- **AC40** Reviewer deactivated after Finish: m2 finishes T1, then m2 is deactivated. `GET /tasks/{T1}` → `reviewer.id` m2, `reviewCompletedAt` set; `GET /users` → m2 `isActive:false`. m1 marks Done → 200.
- **AC41** Holder deactivated before Finish: T1 (holder m1) taken by m2; m1 deactivated; m2 finishes → 200, `ReviewCompletedAt` set, **no** notification row.
- **AC42** Queue: a finished T1 is not in m3's queue (`reviewQueue=true` totalItems excludes it); after AC38 step (5) it is included.
- **AC43** Flags: every row of the "Per-actor flags" table asserted against `GET /tasks/{id}` and the board response for the same caller.
- **AC44** History text, asserted **verbatim** against `GET /tasks/{id}/history` `message`:
  - "Lan Tran took the review"
  - "Lan Tran finished the review"
  - self step-off: "Lan Tran stepped off the review"
  - mgr step-off with reason: "Huy Truong stepped Lan Tran off the review: wrong approval"
  - deactivated reviewer (T3, AC13 step 4): "Huy Truong stepped Max Le off the review: mx left"
  - AssigneeChanged by mgr from m1 to m3: "Huy Truong reassigned the task from {m1.UserName} to {m3.UserName}" (blank and null display names fall back)
  - a `ReviewSteppedOff` row seeded with a FromValue id that resolves to no user: "Huy Truong stepped an unknown user off the review: x"
  - No review-event message contains "Unassigned".
  - `actorName` equals the message's leading label for every event (and is null for System).
- **AC45** Every stored event carries its actor: for `Assigned` (assign and create), `Reopened`, `ReviewTaken` and `ReviewCompleted`, `TaskNotifications.ActorUserId` is NotNull and equals the caller (checked in the DB, not only through the API).
- **AC46** Concurrency (`Task.WhenAll`, 10 rounds per row against real `mydb_test`; each round seeds a fresh task in the start state, holder m1, reviewer m2; both calls use the same `version`). Each round: exactly one 200, and the loser gets its operation's `…Conflict` code (never 500, never two 200s).

  | # | Start | Call A | Call B | DB if A wins | DB if B wins | Loser code |
  |---|---|---|---|---|---|---|
  | C1 | in review | m2 Finish | m2 Step off | finished; +1 ReviewCompleted hist; +1 notif | reviewer null; +1 ReviewSteppedOff; +0 notif | `FinishReview.Conflict` / `StepOffReview.Conflict` |
  | C2 | in review | m2 Finish | m2 Send back | finished; +1 hist; +1 notif | InProgress, reviewer null, finished null; +1 StatusChanged; +1 ReturnedForRework | `FinishReview.Conflict` / `Move.Conflict` |
  | C3 | in review | m2 Finish | mgr Step off "race" | finished; +1; +1 | reviewer null; +1 ReviewSteppedOff | `FinishReview.Conflict` / `StepOffReview.Conflict` |
  | C4 | finished | m1 Mark Done | m2 Send back | Done, reviewer m2, finished kept; +1 StatusChanged; +0 notif | InProgress, both null; +1 StatusChanged; +1 ReturnedForRework | `Move.Conflict` (both) |
  | C5 | finished | m1 Mark Done | mgr Step off "revoke" | Done; +1 StatusChanged | Review, both null; +1 ReviewSteppedOff | `Move.Conflict` / `StepOffReview.Conflict` |

  Hand-computed totals after 10 rounds of a row, with `a` = rounds A won:
  - Exactly 10 new history rows.
  - C1, C3: `ReviewCompleted` history = `ReviewCompleted` notifications = `a`; `ReviewSteppedOff` = 10 − a.
  - C2: `ReviewCompleted` = a; `ReturnedForRework` = 10 − a.
  - C4: `ReturnedForRework` = 10 − a; `ReviewCompleted` notifications added = 0.
  - C5: Done tasks = a; `ReviewSteppedOff` = 10 − a.
  - Invariant R5(c) holds on every task after every round.

  Sequential follow-ups with a fresh version: Finish after a step-off win → `NoReviewer`; self step-off after a Finish win → `AlreadyFinished`; Done after a send-back win → `InvalidTransition`; send back after a Done win → `InvalidTransition`.
- **AC47** F09 regression: the F09 fixture plus `ReviewTaken`/`ReviewCompleted`/`ReviewSteppedOff` rows on its tasks → every scorecard field identical to F09 AC1–AC8. `ReportCalculator` is unchanged.
- **AC48** Existing-data shapes (rows seeded directly): Review + reviewer set + finished null → `canFinishReview` true for the reviewer, `allowedTransitions` for the reviewer = [InProgress], holder [] ; Done + reviewer set + finished null → unchanged Done behaviour, and reopen clears the reviewer; Done + reviewer null → unchanged.
- **AC49** (client) Exactly one `primary` button renders in WorkflowStrip for every row of the per-actor flags table, plus Backlog/Todo/InProgress holder states.
- **AC50** (client) `notificationText` for `ReviewCompleted` renders verbatim: `Lan finished reviewing "Fix the widget" — you can mark it Done`.
- **AC51** (client) Board card, Task detail (Properties panel): no chip text at any width — the same `ReviewerAvatar` indicator, shared between both, instead: no reviewer → empty dashed-ring slot + eye-off badge, `aria-label` "Needs a reviewer"; in review → reviewer avatar, solid warning ring, eye badge, `aria-label` "In review by {name}"; finished → reviewer avatar, solid success ring, check badge, `aria-label` "Review finished by {name}". Deactivated → " (deactivated)" appended to the `aria-label`, ring unchanged. The Properties panel additionally shows the reviewer's name next to the avatar (or the status word "Needs a reviewer" when there is none) and a trailing "· in review"/"· reviewed" word — both the approved mock's row shape (`docs/design/mocks/f11-ui-mock.html`), not a chip.

### Revisions to existing Gate 1 ACs (A1)

- AC6: unchanged result (`ReviewerRequired`). It is now produced by the `RequiresReviewCompleted` block.
- AC7: m3/mgr/adm → Done on T1 in review by m2 → **`ReviewNotFinished`** (was `ActorNotReviewer`).
- AC8: becomes "m2 finishes; m1 marks Done → 200; `ReviewerId` stays m2; `CompletedAt` set". m2 → Done → `ActorNotAssignee`.
- AC9: add `ReviewCompletedAt` null.
- AC11b: "taken and approved by m2" → "taken and finished by m2, marked Done by m1"; add finished null after reopen.
- AC12: renamed to step-off (`step-off-review`, `Task.StepOffReview.*`, `ReviewSteppedOff`); add message assertions (AC44).
- AC13 step 2: m1 → Done on T3 → **`ReviewNotFinished`** (was `ActorNotReviewer`). Steps 3–4 renamed; step 4 adds the verbatim message from AC44.
- AC14: reviewer → **[InProgress]** (was [Done, InProgress]); holder → [] before Finish and [Done] after.
- AC1, AC11, AC16: add the `ActorUserId` NotNull checks (AC45).

A1 adds contradictions 9–12 to "Contradictions in current code / docs" below.

### Open questions (A1), each with a recommended default

- **Q1** Holder deactivated after Finish → nobody can mark Done. *Default:* no override; the reviewer sends back and a Manager reassigns in InProgress. Alternative: `AssignAnyone` may mark Done when the holder is inactive.
- **Q2** Notify the holder when a Manager revokes a finished review (step off)? *Default:* no (consistent with Q6 below); the chip changes and history shows it.
- **Q3** Notify the reviewer when the holder marks Done? *Default:* no.
- **Q4** Confirm that self step-off after Finish is refused. *Default:* refused; use Send back.
- **Q5** Fold Issue 3 (display names in history, the `actorName` semantics) into Gate 1b, or split it out? *Default:* fold in.
- **Q6** Approve the new token `--color-success-surface`. *Default:* yes.
- **Q7** Rename wire names (route, codes, flag, enum name). *Default:* yes, because nothing has shipped.
- **Q8** Was the API run against local `mydb` during the Gate 1 live check (so M1a and M2 are applied there)? It does not change the M1c recommendation; it does change whether `mydb` needs M1c applied before the next live check.

A1's own follow-up doc changes are folded into "Follow-up doc changes" at the end of this file.

## Migration impact on existing data (flag — not decided silently)
- Review tasks at deploy time: reviewer null. **Nobody can approve or send them back until someone takes the review.** Make sure the team knows; each one shows "Needs a reviewer" and is in everyone's queue except the holder's.
- Done tasks: reviewer null forever (no backfill — a backfill would be an `UPDATE`, not additive). "Approved by" falls back to `lastTransition.actor`.
- Sessions without `ReviewTasks` get 403 on Take review until they refresh (≤ 15 min).

## Contradictions in current code / docs (to be amended, not silently)
1. `TaskTransitions.Moves` Review→Done and Review→InProgress (`BE/TaskFlow.Common/Constants/TaskTransitions.cs`) and `TaskService.Move` (~line 207) let **anyone with `MoveTasks` ≠ assignee** approve or send back. R2 changes this.
2. F01 D5 "No separate reviewer role is introduced", SPEC §10.1 "No Reviewer field anywhere", COMING-SOON C1, round-2 B13 "never a reviewer-role field" — all superseded by ADR 0009 once signed.
3. `MyTasksPage.tsx:281` copy "Anyone except the assignee can review." and the "Waiting for a reviewer" chip need new wording.
4. `NotificationBell.tsx:297` renders **every** row as "was sent back for rework" whatever `event` is. New events would be mis-rendered by the current client, so ship BE and FE together.
5. F06 D5 "still one event type" and its catalogue ("adding a second value is a future decision") — this spec is that decision.
6. `CLAUDE.md` In scope "one in-app notification (task sent back for rework)" and constraint "The single notification is in-app (F01 D7)" — scope diff needed. "Out of scope … estimates" is unaffected: this is actual time, not estimates. Flag if you read it differently.
7. F09 R5b credits `reviewWait` to the holder. With a recorded reviewer, Reports could credit it to the reviewer. Not changed now.
8. `TasksController` write actions never call `TrimData()` on main 060a8bd; local branch `chore/f01-trim-data` adds it to `Create`/`Update`/`Reopen`. Recommended to land before Gate 1 (see "Merge order"). If it has landed, the `StepOffReview` action (A1 rename of `ReleaseReview`) calls `request = (TaskStepOffReviewReq)request.TrimData();` like `Reopen`. If not, it follows main. Either way the service tests `ReasonRequired` with `string.IsNullOrWhiteSpace`, and `UnitOfWork` trims on save.
9. (A1) F01 D5: Review→Done is now the holder's move once the review is finished, not "anyone but the assignee". Needs `f01-workflow.md` Revision R4.
10. (A1) SPEC §12.1 "Approve" and "Release review" copy, and `errorMessages.ts` `Task.ReleaseReview.*` and `ActorNotReviewer` "approve or send this back" copy — replaced, see SPEC §12 A1 below.
11. (A1) `WorkflowStrip.tsx:117` renders every move as `primary` (the reviewer saw two primary buttons). Fixed by the one-primary-per-surface rule (SPEC §12 A1).
12. (A1) F04 T3 `actorName` changes from the raw `userName` to the display label (`displayName ?? userName`) — see f04-audit.md :141, :146 examples.

## Missing on main (verified at 060a8bd) — and how F11 treats each
| Item | On main? | Treatment |
|---|---|---|
| Holder-only Start/Submit | **Yes** (`ActorMustBeAssignee`) | relied on |
| 3 InProgress cap (config) | **Yes** | untouched |
| `permissions[]` in login/refresh | **Yes** | `ReviewTasks` added |
| Reports permissions (16/17, 1015/1016) | **Yes** | ids after them |
| `ReviewTasks` permission | No | **new, M2** |
| `Tasks.ReviewerId`, reviewer on responses | No | **new, M1a (Gate 1)** |
| `TimeEntries`, any time tracking | No | **new, M1b (Gate 2)** |
| Notification events beyond ReturnedForRework; `reason` | No | **new** |
| SignalR push for the bell | No (presence only, ADR 0005 C2) | keep 30 s polling |
| `GET /tasks` `reviewQueue` / `reviewerId` filters | No (`assigneeId` exists) | **new, additive** |
| `AssigneeRes.displayName` | No | not added; FE resolves via `GET /users` as today |
| `TrimData()` in `TasksController` | No (unmerged branch) | not required; see contradiction 8 |
| `TimeProvider` / injectable "today" | No | ACs compute `D` with `DateTimeHelper` |
| CI deploy, `/ship` target | No | n/a |

## Gaps
- G1: Note history keeps every note version, but only through history rows; the entry row holds the current note only.
- G2: "Ever holder" relies on `AssigneeChanged` rows. A task created with an assignee that never changed is covered by "current assignee".
- G3: No `TimeProvider`: date-boundary ACs are relative to the test's own computed `D`. A run crossing local midnight is a theoretical flake; the test computes `D` once.
- G4: No reviewer history before deploy (R7).

## Follow-up doc changes (on approval)
- f01-workflow.md: add "Revision R3 (F11)" under D5. f06: event catalogue rows 2–4. f04-audit.md: events 9–13. SPEC §10.1 → "superseded by §12". COMING-SOON C1 → resolved by F11. ROADMAP: unit "F11", slices R3-3 (Gate 1: BE + FE review/bell, M1a + M2) and R3-4 (Gate 2: BE + FE time log, M1b).
- **A1 (on sign-off):** f01-workflow.md: add "Revision R4 (F11 A1)" under D5 — Review→Done becomes the holder's move once the review is finished, superseding R3's "anyone but the assignee" framing for that one edge. f04-audit.md: rename event 10 to `ReviewSteppedOff`, add event 14 `ReviewCompleted`, and note the `actorName` label change (contradiction 12). f06: event catalogue row 5 (`ReviewCompleted`). ROADMAP: add the F11 rows (none exist yet) plus a Gate 1b slice (R3-3b: BE Gate 1b + FE Part A2, M1c). ADR 0009 status line → "Accepted 2026-11-25; amended by 0010".

## Merge order

Both branches below exist only locally (no `origin/` copy); checked with `git merge-tree --write-tree` (leaves the working tree and refs untouched).

**`chore/f01-trim-data`** (1 commit `d5b0858`, base `846973c`): touches `TasksController.cs` (+6: one-line `TrimData()` inserts, each the first statement inside `try {`, in `Create` main 25–56, `Reopen` main 101–132, `Update` main 222–253), four test files, `ROADMAP.md` (+2, a new R14 row), `f01-workflow.md` (+2, a T5 note). **Merges into main 060a8bd with no conflict.** No overlap with the F11 controller text (Gate 1's new actions sit between `Assign` main 322–361 and `Delete` main 363, and no F11 change touches `Create`/`Update`/`Reopen` bodies in the controller). The only overlap is in tests: it adds +18 lines to `TasksReopenControllerTests.cs` and +60 to `TasksControllerTests.cs`, and Gate 1 separately updates reopen/create tests for the new Reopened/Assigned notifications — same files, different hunks, textually compatible but worth a quick look after both land. Not verified: whether its tests still compile and pass on current main (not built in this review); its test edits look like null-forgiveness tweaks plus new whitespace tests, so the risk is judged low.

**`feature/bell-scroll`** (`f4f30f5` feat, `d4401be` revert of it, `c550935` fix; base `2ba4ae7`): net change is one hunk in `NotificationBell.tsx`. **Conflicts with main today**, at main lines 219–241 inside `NotificationBell()` — the `{items.length > 0 && (` block and the `<ul ref={listRef} tabIndex={0} aria-label="Notification list" className="… max-h-[320px] … overflow-y-auto … [scrollbar-gutter:stable]">` opening tag. The branch replaces that with `{notificationsQuery.isSuccess && items.length > 0 && (<ul tabIndex={items.length > 5 ? 0 : undefined} className={clsx(… items.length > 5 && 'max-h-[270px] overflow-y-auto')}>`. Main already solved the same problem differently in `ee0954a`/`8ea7b49` (cap at 320px, list always focusable, `listRef` for paging); merging the branch as written would drop `ref={listRef}` and `aria-label`, breaking paging and labelling. It also overlaps the F11 bell plan at lines 1–13 (new imports), line 52 (doc comment), lines 216–218 and the pinned-row insert just above 219, and lines 297–299 (event-text switch) — so it would conflict again after any merge.

**Recommendation**
1. **Land `chore/f01-trim-data` before Gate 1 starts** (rebase onto main, run the full backend suite with the user's go-ahead, then merge — no new migration involved). It settles contradiction 8 so `ReleaseReview` can call `TrimData()` like `Reopen` does.
2. **Do not merge `feature/bell-scroll`** — main's bell already covers its purpose, and merging it would regress `listRef`/`aria-label`. Closing/deleting it is the user's call. If its one real difference ("focusable only when longer than 5 rows") is still wanted, port it as a two-line change to main's `<ul>` (keeping `listRef` and `aria-label`) before Gate 1's frontend part starts; otherwise it collides with the pinned-row insert.
- `CLAUDE.md` proposed diff: In scope "+ F11 review ownership (Take/Release review), manual Work/Review time log, bell events Assigned/Reopened/ReviewTaken + derived review queue — `docs/features/f11-review-and-time-log.md`, ADR 0009"; constraint "The single notification is in-app" → "Notifications are in-app only (F06 + F11)".
