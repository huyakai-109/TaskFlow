# F11 — Review ownership, time logging, bell events

| | |
|---|---|
| **Source** | User decisions 2026-11-23 (Take review; manual Work/Review time; more bell events). |
| **Status** | **Approved** 2026-11-25 (Gate A, with required edits applied). Nothing built, no migration generated. Delivery in two backend gates (see "Delivery gates"). |
| **Decision record** | [ADR 0009](../adr/0009-review-ownership-and-time-logging.md) |
| **Amends** | F01 D5 (reviewer now owns leaving Review) · SPEC §10.1, COMING-SOON C1, round-2 B13 (reviewer field now allowed) · F06 D5 + event catalogue (3 new stored events) · F04 event list (5 new events) · `CLAUDE.md` scope ("one in-app notification") — proposed diff in "Follow-up doc changes". |
| **Depends on (all on main 060a8bd)** | F01 R2 holder-only Start/Submit (`ActorMustBeAssignee`) · Review/Done assignment lock (`Task.Assign.Locked`) · `AssignAnyone` · F02 cap via `Workflow:MaxInProgressPerAssignee` · `permissions[]` on login/refresh · F08 `DeactivatedAt` · `Workflow:TimeZone` · F09 Reports (read-only consumer). |

## Rules

**Review ownership**
- **R1 Take review.** `PUT /tasks/{id}/take-review` with `version`. Allowed iff: task exists (not soft-deleted) → version matches → `Status == Review` → `ReviewerId == null` → caller ≠ `AssigneeId`. Caller needs `ReviewTasks` (policy, 403). Effect, one `SaveChanges()`: `ReviewerId = caller`, `Version` bumped, `TaskHistory ReviewTaken`, `TaskNotification ReviewTaken` to the holder (R14).
- **R2 Leaving Review.** `Review→Done` and `Review→InProgress` additionally require `ReviewerId != null` (`Task.Move.ReviewerRequired`) and `caller == ReviewerId` (`Task.Move.ActorNotReviewer`). Checked after D5's `ActorIsAssignee` and before `AssigneeRequired`/capacity. Applies to every role; there is no force-Done.
- **R3 Release review.** `PUT /tasks/{id}/release-review` with `version`, `reason?`. Allowed for the current reviewer (reason optional), or for a holder of `AssignAnyone` (Manager/Admin) with a non-blank reason (`Task.ReleaseReview.ReasonRequired`). Others → `Task.ReleaseReview.NotPermitted`. Only in `Review` with a reviewer set. Effect: `ReviewerId = null`, `Version` bumped, `TaskHistory ReviewReleased` (From = old reviewer id, Reason). No stored notification (Q6). The task re-enters the review queue automatically.
- **R4 Clearing.** `Review→InProgress` (send back) clears `ReviewerId`; `Done→Review` (reopen) clears it; `InProgress→Review` (submit) leaves it null. `Review→Done` keeps it. No history row is written for these implicit clears: the rule is deterministic from `StatusChanged`/`Reopened`.
- **R5 Invariants.** (a) `ReviewerId != null ⇒ Status ∈ {Review, Done}`. (b) In `Review`, `ReviewerId != AssigneeId` (holder cannot take, and assignment is locked in Review/Done). Holder changes therefore never meet a reviewer: they happen only in Backlog/Todo/InProgress, where `ReviewerId` is null.
- **R6 Deactivated users.** Deactivation does not touch `ReviewerId` (f08 "nothing changes about the tasks"). A deactivated reviewer's task stays blocked until a Manager/Admin releases it (R3). Deactivated users cannot log in, so they can neither take nor be notified. A deactivated reviewer still renders by name, with `isActive:false` from `GET /users`.
- **R7 Existing data.** No backfill. Review tasks at migration time have no reviewer and appear in the review queue. Done tasks have `reviewer: null`; the UI uses `lastTransition.actor` as "approved by".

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

- **R15 ReviewRequested is derived, never stored.** Queue = `Status = Review ∧ ReviewerId IS NULL ∧ AssigneeId ≠ caller ∧ !IsDeleted`, empty when the caller lacks `ReviewTasks`. Fan-out 0, de-duplication by construction, auto-resolves on take, release (re-appears), leaving Review, and delete. **The badge counts unread stored notifications only** (Q4). The queue count is shown in the bell's pinned row.
- **R16 Delivery.** Polling, unchanged: `refetchInterval: 30_000` on the list and on the unread count. The queue count is polled at the same interval under `['board','review-queue']`, so every existing `['board']` invalidation refreshes it. No SignalR push (ADR 0005 C2 stays deferred).

## Permissions matrix

| Action | Member | Manager | Admin | Notes |
|---|---|---|---|---|
| Take review (not holder) | ✓ | ✓ | ✓ | `ReviewTasks`; holder → `ActorIsAssignee` |
| Approve (→Done) / send back | reviewer only | reviewer only | reviewer only | no override |
| Release own review | ✓ | ✓ | ✓ | reason optional |
| Release someone else's review | ✗ `NotPermitted` | ✓ reason required | ✓ reason required | `AssignAnyone` |
| See review queue | ✓ | ✓ | ✓ | `ReviewTasks` |
| Log Work time | if ever holder | if ever holder | if ever holder | not in Backlog |
| Log Review time | if ever reviewer | if ever reviewer | if ever reviewer | |
| Log on behalf of others | ✗ | ✗ | ✗ | Q1 |
| Edit/delete own entry ≤ 7 days | ✓ | ✓ | ✓ | |
| Edit/delete others' entries | ✗ | ✗ | ✗ | Q2 |
| View entries + totals | ✓ | ✓ | ✓ | `ViewTasks` |

## Endpoints

All responses use the house envelope. Business failures → 400 with `errorCode`; shape failures → `Request.Validation.Failed` with `validates[]`; 401/403 from the framework; `…Exception` → 500.

| # | Verb route | Policy | Request | Success |
|---|---|---|---|---|
| 1 | PUT `tasks/{id}/take-review` | `ReviewTasks` | body `{ version: Guid [Required] }` | `ResultRes<TaskDetailRes>` |
| 2 | PUT `tasks/{id}/release-review` | `ReviewTasks` | body `{ version [Required], reason: string? [MaxLength(500)] }` | `ResultRes<TaskDetailRes>` |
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
// TaskSummaryRes / TaskDetailRes  (+3 fields)
"reviewer": { "id": 7, "userName": "member2" } | null,   // AssigneeRes shape; display name from GET /users, as for assignee
"canTakeReview": true,     // Review ∧ no reviewer ∧ caller ≠ assignee ∧ caller has ReviewTasks
"canReleaseReview": false, // Review ∧ reviewer set ∧ (caller = reviewer ∨ caller has AssignAnyone)
// allowedTransitions out of Review now only appear for caller == reviewer

// NotificationRes (+1 field, +3 enum values)
"event": "ReturnedForRework" | "Assigned" | "Reopened" | "ReviewTaken",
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

## Error codes

All 400 except `Exception` (500).

`TaskControllerMS`:
- **Move** adds `Task.Move.ReviewerRequired` and `Task.Move.ActorNotReviewer`.
- `Task.TakeReview.{NotFound, Conflict, NotInReview, AlreadyTaken, ActorIsAssignee, Exception}`
- `Task.ReleaseReview.{NotFound, Conflict, NotInReview, NoReviewer, NotPermitted, ReasonRequired, Exception}`

Validation orders:
- Take review: NotFound → Conflict → NotInReview → AlreadyTaken → ActorIsAssignee.
- Release review: NotFound → Conflict → NotInReview → NoReviewer → NotPermitted → ReasonRequired.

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
| ReviewReleased | 10 | releaser | old reviewer id | null | optional / required for others | self: `{actor} stepped off the review`; other: `{actor} released {reviewer}'s review: {reason}` |
| TimeLogged | 11 | owner | null | `id\|user\|kind\|min\|date` | note | `{actor} logged 1h 30m of work for 2026-11-20` (+ `: {note}`) |
| TimeEntryEdited | 12 | owner | old value | new value | new note | `{actor} changed a time entry from 1h 30m work on 2026-11-20 to 2h work on 2026-11-19` |
| TimeEntryDeleted | 13 | owner | old value | null | null | `{actor} deleted a time entry: 45m review on 2026-11-20` |

Duration text: `{h}h {m}m`, omitting a zero part (`45m`, `2h`). Kind in lowercase ("work"/"review"). Reviewer names are resolved like `AssigneeChanged` ids (`TaskHistoryService`, batch, `IgnoreQueryFilters`).

F09: `ReportCalculator` ignores all five new events (regression AC28).

## Delivery gates

| Gate | Backend | Migrations | Frontend (ships in the same PR as its backend gate) | ACs |
|---|---|---|---|---|
| **1 — Review + bell** | ReviewerId, take/release, Move/Reopen/Assign/Create changes, 3 stored events + `reason`, `reviewQueue`/`reviewerId` filters, history events 9–10 | M1a, M2 | Reviewer row, Take/Release, Approve/Send back gating, board card, My tasks sections, bell event text + pinned queue row | AC1–AC22 |
| **2 — Time log** | `TimeEntries`, endpoints 5–9, history events 11–13 | M1b | Time log panel, Log time / Edit entry dialog, duration parsing (R8a) | AC23–AC33 |

Gate 1 must not merge to `main` without its frontend part. Two reasons: the current client renders every notification as "sent back for rework" (contradiction 4), and it has no Take review action, so nobody could approve anything. Gate 2 depends only on Gate 1: R9's "ever reviewer" reads `ReviewTaken` history rows.

## Data model / migrations (`MyDbContext` only; all three **Additive**; each needs its own apply approval)

Order: **M1a → M2** (Gate 1), then **M1b** (Gate 2). Each is generated only after the previous one has been reviewed.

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
8. `TasksController` write actions never call `TrimData()` on main 060a8bd; local branch `chore/f01-trim-data` adds it to `Create`/`Update`/`Reopen`. Recommended to land before Gate 1 (see "Merge order"). If it has landed, the new `ReleaseReview` action calls `request = (TaskReleaseReviewReq)request.TrimData();` like `Reopen`. If not, it follows main. Either way the service tests `ReasonRequired` with `string.IsNullOrWhiteSpace`, and `UnitOfWork` trims on save.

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

## Merge order

Both branches below exist only locally (no `origin/` copy); checked with `git merge-tree --write-tree` (leaves the working tree and refs untouched).

**`chore/f01-trim-data`** (1 commit `d5b0858`, base `846973c`): touches `TasksController.cs` (+6: one-line `TrimData()` inserts, each the first statement inside `try {`, in `Create` main 25–56, `Reopen` main 101–132, `Update` main 222–253), four test files, `ROADMAP.md` (+2, a new R14 row), `f01-workflow.md` (+2, a T5 note). **Merges into main 060a8bd with no conflict.** No overlap with the F11 controller text (Gate 1's new actions sit between `Assign` main 322–361 and `Delete` main 363, and no F11 change touches `Create`/`Update`/`Reopen` bodies in the controller). The only overlap is in tests: it adds +18 lines to `TasksReopenControllerTests.cs` and +60 to `TasksControllerTests.cs`, and Gate 1 separately updates reopen/create tests for the new Reopened/Assigned notifications — same files, different hunks, textually compatible but worth a quick look after both land. Not verified: whether its tests still compile and pass on current main (not built in this review); its test edits look like null-forgiveness tweaks plus new whitespace tests, so the risk is judged low.

**`feature/bell-scroll`** (`f4f30f5` feat, `d4401be` revert of it, `c550935` fix; base `2ba4ae7`): net change is one hunk in `NotificationBell.tsx`. **Conflicts with main today**, at main lines 219–241 inside `NotificationBell()` — the `{items.length > 0 && (` block and the `<ul ref={listRef} tabIndex={0} aria-label="Notification list" className="… max-h-[320px] … overflow-y-auto … [scrollbar-gutter:stable]">` opening tag. The branch replaces that with `{notificationsQuery.isSuccess && items.length > 0 && (<ul tabIndex={items.length > 5 ? 0 : undefined} className={clsx(… items.length > 5 && 'max-h-[270px] overflow-y-auto')}>`. Main already solved the same problem differently in `ee0954a`/`8ea7b49` (cap at 320px, list always focusable, `listRef` for paging); merging the branch as written would drop `ref={listRef}` and `aria-label`, breaking paging and labelling. It also overlaps the F11 bell plan at lines 1–13 (new imports), line 52 (doc comment), lines 216–218 and the pinned-row insert just above 219, and lines 297–299 (event-text switch) — so it would conflict again after any merge.

**Recommendation**
1. **Land `chore/f01-trim-data` before Gate 1 starts** (rebase onto main, run the full backend suite with the user's go-ahead, then merge — no new migration involved). It settles contradiction 8 so `ReleaseReview` can call `TrimData()` like `Reopen` does.
2. **Do not merge `feature/bell-scroll`** — main's bell already covers its purpose, and merging it would regress `listRef`/`aria-label`. Closing/deleting it is the user's call. If its one real difference ("focusable only when longer than 5 rows") is still wanted, port it as a two-line change to main's `<ul>` (keeping `listRef` and `aria-label`) before Gate 1's frontend part starts; otherwise it collides with the pinned-row insert.
- `CLAUDE.md` proposed diff: In scope "+ F11 review ownership (Take/Release review), manual Work/Review time log, bell events Assigned/Reopened/ReviewTaken + derived review queue — `docs/features/f11-review-and-time-log.md`, ADR 0009"; constraint "The single notification is in-app" → "Notifications are in-app only (F06 + F11)".
