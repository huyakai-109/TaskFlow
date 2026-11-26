# F11 — backend-lead brief (two gates)

You are `backend-lead`. Contract: `docs/features/f11-review-and-time-log.md` (approved 2026-11-25) · ADR `docs/adr/0009-review-ownership-and-time-logging.md` · house rules: `CLAUDE.md` "How this codebase works", `.claude/rules/backend.md`, `database.md`, `testing.md`. Branch: `feature/r3-review-logtime`. You may commit on it; **never push**. Gate 1 and Gate 2 are separate runs; **do not start Gate 2 until the user has accepted Gate 1.**

## Rules for both gates
- Follow main 060a8bd's patterns exactly: `TasksController`/`TaskService` for Gate 1; a new controller + service pair for Gate 2 modelled on `NotificationsController`/`NotificationService`. Envelope first; per-action `try`/`catch (Exception ex)` → `Logger.LogError(ex, "…")` → `InternalServerError`. Error codes are constants (`TaskControllerMS`, new `TimeEntryControllerMS`), never literals. Entities are built by explicit assignment, never `Mapper.Map<Entity>`.
- One `SaveChanges()` per operation, except time-entry **create** (explicit transaction, Recipe 8, precedent `TaskService.Create` ~line 133: everything inside the execution strategy, catch outside it).
- **Concurrency (ROADMAP R13).** Every new write inserts an FK child (`TaskHistories`, `TaskNotifications`, `TimeEntries`) and updates a parent (`Tasks` or `Users`) in the same commit. Expect MySQL deadlock 1213 as well as `DbUpdateConcurrencyException`. Catch both and map them to the operation's `…Conflict` code, logged at `Warning` (precedent: `TaskService.Move`'s `IsDeadlock`). A 500 in any concurrency AC is a defect.
- **Migrations.** `--context MyDbContext` always. After generating a migration, **stop**. Report its full `Up()`/`Down()` and the snapshot diff, and wait for the user's approval before anything applies it (`dotnet test` applies it to `mydb_test`; running the API applies it to `mydb`). One approval per migration.
- **Existing tests.** Never delete, skip or weaken a test. A test that encodes a rule F11 changes (e.g. a non-assignee approving without a reviewer) is updated to the new rule. List every such test in your report with old assertion → new assertion and the f11 rule that drives it.
- Every DB-touching test class carries `[Collection(DatabaseCollection.Name)]`.
- **Placement in `TasksController.cs`:** put the new actions **between `Assign` and `Delete`**. Do not edit the bodies of `Create`, `Update` or `Reopen` in the controller; their changes belong in `TaskService`. This keeps you clear of `chore/f01-trim-data`'s hunks. If that branch has landed on main before you start, call `request = (TaskReleaseReviewReq)request.TrimData();` in `ReleaseReview` like `Reopen` does. Otherwise do not.

---

## GATE 1 — Review ownership + bell (f11 R1–R7, R14–R16; ACs 1–22)

### Common (`BE/TaskFlow.Common`)
- `TaskTransitions`: add `bool ActorMustBeReviewer = false` to `TaskTransition` and set it `true` on Review→Done and Review→InProgress. `AllowedFor` gains a `long? reviewerId` parameter: an `ActorMustBeReviewer` edge is offered only when `reviewerId == actorUserId`. Update every caller (grep `AllowedFor(`).
- `TaskNotificationEvent`: `Assigned = 2, Reopened = 3, ReviewTaken = 4`.
- `TaskHistoryEvent`: `ReviewTaken = 9, ReviewReleased = 10` (11–13 are Gate 2).
- `Permissions.Tasks.ReviewTasks = "ReviewTasks"`. Add it to `Permissions.All` and **append** it at the end of the Admin, Manager and Member `AllowedPermissions` lists.
- `TaskControllerMS`: `Move.ReviewerRequired`, `Move.ActorNotReviewer`; groups `TakeReview.{NotFound, Conflict, NotInReview, AlreadyTaken, ActorIsAssignee, Exception}` and `ReleaseReview.{NotFound, Conflict, NotInReview, NoReviewer, NotPermitted, ReasonRequired, Exception}`, values in the `"Task.TakeReview.NotFound"` style.
- `TaskHistoryMessages` for events 9 and 10 (f11 "History event shapes"). Reviewer ids are resolved like `AssigneeChanged` (batch lookup, `IgnoreQueryFilters`).

### DataAccess
- `TaskItem.ReviewerId` (`long?`) + `TaskItemConfiguration` FK → `User`, `DeleteBehavior.Restrict`. Add no navigation property unless the existing assignee FK has one; match whatever it does.
- `TaskNotification.Reason` (`string`, max 500, nullable) + configuration.
- Generate **M1a `AddTaskReviewerAndNotificationReason`** → STOP, report, wait for approval.
- Stop gate for M2: re-count the three `AllowedPermissions` lists and run `SELECT Id FROM RoleClaims WHERE Id IN (18,1017,2006)` on `mydb_test` (read-only on `mydb` only if the user permits). Any row present → stop and report. Expected ids: Admin **18**, Manager **1017**, Member **2006**.
- Generate **M2 `AddReviewTasksPermission`** (RoleClaims `InsertData`, same seed timestamps as `AddReportPermissions`; `Down()` deletes the three ids) → STOP, report, wait for approval.

### BusinessLogic (`TaskService`, DTOs, `NotificationService`)
- **TakeReview(id, version, actor, permissions)**: checks in this order — NotFound → Conflict (version) → NotInReview → AlreadyTaken → ActorIsAssignee. Then set `ReviewerId = actor`, bump `Version`, add a `ReviewTaken` history row (From null, To actor id string), and add a `ReviewTaken` notification to the holder (R14 filter below). One `SaveChanges()`, then the two-catch pattern → `TakeReview.Conflict`.
- **ReleaseReview(id, version, reason, actor, permissions)**: checks in this order — NotFound → Conflict → NotInReview → NoReviewer → NotPermitted (caller ≠ reviewer and caller lacks `AssignAnyone`) → ReasonRequired (caller ≠ reviewer and `string.IsNullOrWhiteSpace(reason)`). Then set `ReviewerId = null`, bump `Version`, and add a `ReviewReleased` history row (From old reviewer id, To null, Reason). **No notification.**
- **Move**: after the existing D5 `ActorIsAssignee` check and before `AssigneeRequired`/capacity, when `edge.ActorMustBeReviewer`: `ReviewerId == null` → `Move.ReviewerRequired`; `ReviewerId != actor` → `Move.ActorNotReviewer`. No role override. On Review→InProgress set `ReviewerId = null`. On Review→Done keep it. The `ReturnedForRework` notification is unchanged.
- **Reopen**: set `ReviewerId = null`. Add a `Reopened` notification to `AssigneeId` with `Reason` = the reopen reason (R14 filter).
- **Assign**: when the new assignee is non-null and differs from the old one, add an `Assigned` notification (R14 filter). The Review/Done lock is unchanged.
- **Create**: when `assigneeId` is set and differs from the caller, add an `Assigned` notification inside the existing transaction, in the second `SaveChanges()` step with the history row.
- **R14 filter (new events only; `ReturnedForRework` stays as it is)**: write nothing when recipient == actor, or when the recipient user is soft-deleted (not found through the query filter) or has `DeactivatedAt != null`. Look the recipient up with no tracking. Do not load and track that `Users` row: Assign already tracks the target assignee for the capacity bump, so reuse that instance where it exists.
- **Read DTOs** (`TaskSummaryResDto`, `TaskDetailResDto`): `Reviewer` (same shape as the assignee: id, userName; resolved in the same query or batch, no N+1), `CanTakeReview`, `CanReleaseReview` (f11 "Shapes"), and `AllowedTransitions` from the new `AllowedFor`. This applies to the board, the list and the detail.
- **GetList**: new optional `reviewQueue` (`bool?`) and `reviewerId` (`long?`).
  - `reviewQueue == true`: if the caller lacks `ReviewTasks`, return an empty page. If a `status` other than Review is given, return an empty page. Otherwise filter on `Status == Review && ReviewerId == null && (AssigneeId == null || AssigneeId != caller)`; the soft-delete filter applies as usual.
  - `reviewerId`: filter on `ReviewerId == reviewerId`.
  - Ordering stays `ApplyColumnOrder`, unchanged. Paging is async.
- **NotificationResDto**: `Reason`. The existing `Event` now carries the four values.

### Api
- `TasksController.TakeReview` — `PUT {id:long}/take-review`, `[Authorize(Policy = Permissions.Tasks.ReviewTasks)]`, body `TaskTakeReviewReq { [Required] Guid Version }`, returns `ResultRes<TaskDetailRes>`.
- `TasksController.ReleaseReview` — `PUT {id:long}/release-review`, policy `ReviewTasks`, body `TaskReleaseReviewReq { [Required] Guid Version; [MaxLength(500)] string? Reason }`, returns `ResultRes<TaskDetailRes>`.
- `TaskGetListReq` + `ReviewQueue` (`bool?`) + `ReviewerId` (`long?`, `[Range(1, long.MaxValue)]`), passed through `GetList`.
- `TaskSummaryRes`/`TaskDetailRes` + `Reviewer` (`AssigneeRes?`), `CanTakeReview`, `CanReleaseReview`. `NotificationRes` + `Reason`. Mapper profiles updated.

### Tests (ACs 1–22; fixture F11 including **T6**)
- New classes, e.g. `TasksReviewControllerTests` (AC1–AC15, including AC11a/AC11b and AC13's six steps in order) and `NotificationsEventsControllerTests` (AC16–AC22). AC5 is `Task.WhenAll`, 10 rounds against real `mydb_test`: one 200, one `TakeReview.Conflict`, never 500. AC19 forces an FK failure using the `Move_RealDatabaseFailure…` precedent.
- Update existing tests that approve or send back without a reviewer (expect `TasksMoveControllerTests`, `TasksReopenControllerTests`, `NotificationsControllerTests`, F09 `ReportsControllerTests` if they move tasks through HTTP), and list them in your report.
- Verify with `dotnet build BE/TaskFlow.sln -c Debug` and `dotnet test BE/TaskFlow.Tests` (only after the M1a and M2 apply approvals). Report counts passed/failed/skipped and the before/after test counts.

### Gate 1 hand-off
Answer first, then: files changed, both migrations (`Up`/`Down`), the stop-gate query result, the list of updated existing tests, the AC → test map, verification block, and anything not verified. Status **Ready for Review**. The frontend Part A must land in the same PR. Do not merge alone.

---

## GATE 2 — Time log (f11 R8–R13; ACs 23–32; AC28 regression)

Start only after the user accepts Gate 1 (Gate 2 reads `ReviewTaken` history rows).

### Common
- `TimeEntryKind { Work = 1, Review = 2 }`.
- `TaskHistoryEvent`: `TimeLogged = 11, TimeEntryEdited = 12, TimeEntryDeleted = 13` + `TaskHistoryMessages` (duration `{h}h {m}m` omitting a zero part; kind in lowercase).
- `TimeEntryRules` (new, beside `ReportRules.cs`): `MinMinutesPerEntry = 1`, `MaxMinutesPerEntry = 960`, `MaxMinutesPerDay = 960`, `MaxBackdateDays = 30`, `EditWindowDays = 7`, `NoteMaxLength = 500`. Use these constants everywhere, including the `[Range]`/`[MaxLength]` attributes, the check constraint and `limits` in the summary.
- `TimeEntryControllerMS` at `BE/TaskFlow.Common/Constants/Messages/TimeEntryControllerMS.cs`, with the groups and order from f11 "Error codes".

### DataAccess
- `TimeEntry : BaseEntity, IIsDeletedEntity` + `TimeEntryConfiguration` (FKs Restrict, check constraint, the two composite indexes, `HasQueryFilter(!IsDeleted)`, `Version` as concurrency token), registered in `MyDbContext.OnModelCreating`. `Nullable` stays disabled in this project.
- Generate **M1b `AddTimeEntries`** (f11 Data model) → STOP, report `Up`/`Down` + snapshot diff, wait for approval.

### BusinessLogic — `ITimeEntryService` / `TimeEntryService` (registered scoped in `CoreDependencyConfiguration.AddServices`)
- `today = DateTimeHelper.GetDtOffset().ToDateInZone(workflow time zone)`. The task's created local date is `task.CreatedAt.ToDateInZone(zone)`.
- **Eligibility (R9)**, task-scoped queries filtered by `TaskId` first:
  - holders = current `AssigneeId` ∪ `FromValue`/`ToValue` of the task's `AssigneeChanged` rows.
  - reviewers = current `ReviewerId` ∪ `ToValue` of its `ReviewTaken` rows.
  - Compare against `actor.ToString()`.
- **Create**: checks in this order — TaskNotFound → StatusNotAllowed (Work in Backlog) → NotHolder/NotReviewer → FutureDate → TooOld → BeforeTaskCreated → DailyLimitExceeded (sum of the owner's non-deleted minutes on `workedOn` + new ≤ 960). Then inside the execution strategy + explicit transaction:
  - load the owner's `User` tracked, bump `ConcurrencyStamp`, add the entry, `SaveChanges()`;
  - add the `TimeLogged` history row (value `"{id}|{userId}|{kind}|{minutes}|{workedOn:yyyy-MM-dd}"`, Reason = note), `SaveChanges()`, commit.
  - Catch concurrency and 1213 **outside** the strategy → `Create.Conflict`.
- **Update**: checks in this order — NotFound (also when the entry's task ≠ route task, or the entry or task is soft-deleted) → Conflict → NotOwner → EditWindowClosed (`now ≥ CreatedAt + 7 days`) → FutureDate → TooOld → BeforeTaskCreated → DailyLimitExceeded (sum excludes the edited row). Bump `Version` and the owner's `ConcurrencyStamp`, add the `TimeEntryEdited` history row (From old value, To new value, Reason new note). One `SaveChanges()`, two-catch pattern. `kind` is not editable.
- **Delete**: checks in this order — NotFound → Conflict → NotOwner → EditWindowClosed. Then `Remove` (UnitOfWork turns it into a soft delete) and add the `TimeEntryDeleted` history row (From old value). One `SaveChanges()`.
- **GetList**: paged (async), ordered `WorkedOn desc, CreatedAt desc, Id desc`. User names come from `IgnoreQueryFilters()`; `isActive = !IsDeleted && DeactivatedAt == null`. Set `canEdit`/`canDelete` (owner and inside the window).
- **GetSummary**: totals by kind and by user in one grouped query. `byUser` ordered by `displayName ?? userName`, then id. Include `canLogWork`, `canLogReview`, `today` and `limits`.
- `TaskHistoryService`: render events 11–13 (parse the pipe value; resolve user ids in the existing batch).
- `ReportCalculator` is **not** changed.

### Api
- `TimeEntriesController`, route `api/v{version:apiVersion}/tasks/{taskId:long}/time-entries`, plus the `time-summary` action (f11 endpoints 5–9). Policy `ViewTasks`; R9 is enforced in the service. Write actions with a string field call `TrimData()` if the trim branch has landed (same rule as Gate 1). `TimeEntryMapper.cs`.

### Tests (ACs 23–32 + AC28 regression)
- `TimeEntriesControllerTests` + `TimeEntriesConcurrencyTests`. AC27: two `Task.WhenAll` POSTs of 500 each, 10 rounds with a reset between rounds; each round one 200 and the other `DailyLimitExceeded` or `Create.Conflict`; DB sum ≤ 960; never 500.
- AC28: the F09 fixture plus the new history rows → every scorecard figure equals F09 AC1–AC8.
- AC33 is frontend; not yours.
- Verification as in Gate 1, after the M1b apply approval.

### Gate 2 hand-off
Same shape as Gate 1. The frontend Part B lands in the same PR.

---

## GATE 1b — Amendment A1: Finish review, holder marks Done, Step off review, history names (f11 A1: R1a, R2–R7a, ACs 34–48 + A1 revisions; ADR 0010)

Start only after the user signs off ADR 0010 and the f11 Amendment A1. Same branch, same rules as Gate 1. Gate 1 + 1b ship in **one** PR with frontend Parts A + A2.

### Common
- `TaskTransition`: add `bool RequiresReviewCompleted = false`. Review→Done becomes `ActorMustNotBeAssignee: false, ActorMustBeAssignee: true, RequiresReviewCompleted: true` (drop `ActorMustBeReviewer` on it). Review→InProgress is unchanged (`ActorMustNotBeAssignee`, `ActorMustBeReviewer`).
- `AllowedFor(..., long? reviewerId = null, bool reviewCompleted = false)`: skip a `RequiresReviewCompleted` edge unless `reviewerId != null && reviewCompleted`. The existing `ActorMustBeAssignee` branch then restricts it to the holder (no takeover: From ≠ Todo). Update every caller (grep `AllowedFor(`).
- `TaskHistoryEvent`: rename `ReviewReleased` → `ReviewSteppedOff` (**int 10 unchanged**); add `ReviewCompleted = 14`. `TaskNotificationEvent.ReviewCompleted = 5`.
- `TaskControllerMS`: add `Move.ReviewNotFinished`; add the `FinishReview` group; rename the `ReleaseReview` group to `StepOffReview` (`"Task.StepOffReview.*"`) and add `AlreadyFinished`. Groups and orders as in f11 "Error codes".
- `TaskHistoryMessages.Build`: add `reviewerName` and rename `isSelfRelease` → `isSelfStepOff`. Stop passing the reviewer through `fromAssigneeName`. Add `ReviewCompleted` → `{actor} finished the review`. `ReviewSteppedOff` texts are exactly as in f11 "History event shapes". Unresolved reviewer → "an unknown user". `DisplayAssignee`/"Unassigned" stays assignee-only.
- Person label helper: extract `TaskService.DisplayNameOrUserName` into `BE/TaskFlow.Common/Helpers/PersonNameHelper.cs` as `public static string Label(string? displayName, string userName)` (trimmed non-blank DisplayName, else UserName). This is its second real use. `TaskService` calls it; `ReportService` is **not** touched (report its `?? ` inconsistency, don't fix it).

### DataAccess
- `TaskItem.ReviewCompletedAt` (`DateTimeOffset?`), configured like `CompletedAt` (`datetime(6)`), no index.
- Generate **M1c `AddTaskReviewCompletedAt`** (`--context MyDbContext`). Do **not** edit M1a or M2. Expected `Up`: one `AddColumn<DateTimeOffset>("ReviewCompletedAt", "Tasks", "datetime(6)", nullable: true)`; `Down`: one `DropColumn`. Anything else in the diff (index, FK, other tables) → stop and report.
- **STOP GATE (M1c).** Report the full `Up()`/`Down()`, the snapshot diff, and `dotnet ef migrations script AddReviewTasksPermission AddTaskReviewCompletedAt --context MyDbContext` output. Wait for the user's explicit approval before **anything** applies it: `dotnet test` (→ `mydb_test`) and running the API (→ `mydb`, `AutoMigration=true`) each count. Also ask the user whether local `mydb` already has M1a/M2 (the Gate 1 live check). Do not run the API to find out.

### BusinessLogic — `TaskService`
- **FinishReview(id, version, actor, permissions)**: NotFound → Conflict → NotInReview → NoReviewer → NotReviewer → AlreadyFinished. Then `ReviewCompletedAt = DateTimeHelper.GetDtOffset()`, bump `Version`, add history `ReviewCompleted` (From null, To actor id), add a `ReviewCompleted` notification to `AssigneeId` via `ShouldNotify`. One `SaveChanges()`, two-catch pattern → `FinishReview.Conflict` (`LogWarning(ex, …)` on 1213).
- **StepOffReview** (rename of `ReleaseReview`): add `AlreadyFinished` (caller == reviewer ∧ finished) between NotPermitted and ReasonRequired. Clear `ReviewerId` **and** `ReviewCompletedAt`. History `ReviewSteppedOff`. Still no notification.
- **Move**: after the `ActorMustBeReviewer` block and before the `ActorMustBeAssignee` block: `if (edge.RequiresReviewCompleted)` → `ReviewerId == null` → `Move.ReviewerRequired`; `ReviewCompletedAt == null` → `Move.ReviewNotFinished`. Send back clears both fields. Done keeps both.
- **Reopen**: clear `ReviewCompletedAt` too.
- **Flags**: `CanFinishReview`, `CanStepOffReview` (rename; new rule in f11 "Shapes"), `ReviewCompletedAt` on summary/detail/board DTOs; `BuildAllowedTransitions` passes `task.ReviewCompletedAt.HasValue`.
- **GetList `reviewQueue`**: unchanged (`ReviewerId == null` already excludes finished tasks). Add no clause.

### BusinessLogic — `TaskHistoryService` (Issue 2 + Issue 3)
- Actor: select the actor's `UserName` and `DisplayName` in the existing join and set `ActorName = PersonNameHelper.Label(...)` in memory (do not rely on SQL translation of `IsNullOrWhiteSpace`).
- One batched `Users` lookup (`IgnoreQueryFilters().AsNoTracking()`) over the ids parsed from: `AssigneeChanged` From/To, `ReviewTaken` To, `ReviewCompleted` To, `ReviewSteppedOff` From. Map id → label. No per-row query.
- `ReviewSteppedOff`: `isSelfStepOff = ActorUserId.HasValue && long.TryParse(FromValue, out var r) && r == ActorUserId.Value`. Pass `reviewerName` = label of `r`, or null.
- Assignee names use the same label (Issue 3, all events).

### Api
- `TasksController.FinishReview` — `PUT {id:long}/finish-review`, policy `ReviewTasks`, body `TaskFinishReviewReq { [Required] Guid Version }`, `ResultRes<TaskDetailRes>`. It sits beside `TakeReview`, between `Assign` and `Delete`.
- Rename `ReleaseReview` → `StepOffReview` (`PUT {id:long}/step-off-review`, `TaskStepOffReviewReq`, DTO, mapper). `TaskSummaryRes`/`TaskDetailRes`: `ReviewCompletedAt`, `CanFinishReview`, `CanStepOffReview` (remove `CanReleaseReview`).

### Tests
- New `TasksReviewCompletionControllerTests` (`[Collection(DatabaseCollection.Name)]`): AC34–AC44, AC48. `TasksReviewConcurrencyTests`: AC46 C1–C5, 10 rounds each, with the hand-computed totals. Extend `NotificationsEventsControllerTests` for AC45 (`ActorUserId` NotNull and equal to the actor, read from the DB, for Assigned (assign + create), Reopened, ReviewTaken, ReviewCompleted). AC47: extend the F09 regression.
- **History messages are asserted as exact strings** (`Assert.Equal("Huy Truong stepped Lan Tran off the review: wrong approval", entry.Message)`). `Contains`/`NotEmpty` is not acceptable: Gate 1 shipped the "released Unassigned's review:" bug because no test read the text.
- Revise existing tests (old → new, with the f11 A1 rule, listed in your report). Expected at least:
  - `TasksReviewControllerTests`: `Move_Refuses_ReviewToDone_WhenCallerIsNotTheReviewer_NoRoleOverride` (→ `ReviewNotFinished`); `Move_ReviewToDone_ByTheReviewer_Succeeds_KeepsReviewerId_SetsCompletedAt` (→ finish + holder Done; reviewer → `ActorNotAssignee`); `Reopen_AfterTakenAndApproved_…`; the three `ReleaseReview_*`; `DeactivatedReviewer_SixStepFlow_InOrder` (step 2 → `ReviewNotFinished`); `AllowedTransitions_FromReview_OnlyOfferDoneAndInProgress_ToTheReviewer` (→ [InProgress]; holder [Done] after finish); `TakeReview_And_ReleaseReview_Return401_WhenAnonymous`.
  - Every other file that takes a review and then moves to Done: `TasksMoveControllerTests`, `TasksReopenControllerTests`, `TasksAssignControllerTests`, `TasksBoardOrderingControllerTests`, `TaskOverdueScanServiceTests`, `NotificationsEventsControllerTests` (grep `take-review`).
  - Update shared helpers rather than each call site where a helper exists.
- Verify: `dotnet build BE/TaskFlow.sln -c Debug`; `dotnet test BE/TaskFlow.Tests` **only after the M1c apply approval**. Report before/after counts.

### Gate 1b hand-off
Answer first, then: files changed; M1c `Up`/`Down` + snapshot diff; the apply approval you received; the list of revised tests (old → new, rule); AC → test map (AC34–AC48 + A1 revisions); verification block; not verified. Status **Ready for Review**. Do not start Gate 2.
