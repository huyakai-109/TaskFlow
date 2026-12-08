# 0010 — Review completion is recorded; the holder marks Done; "Release review" becomes "Step off review"

Status: **Proposed** (architect, 2026-11-26; awaiting the user's sign-off). Amends [ADR 0009](0009-review-ownership-and-time-logging.md) decision 2 and F01 D5 (Review→Done). Contract: [f11-review-and-time-log.md](../features/f11-review-and-time-log.md) "Amendment A1 (Gate 1b)".

## Context
Live testing of Gate 1 showed that a reviewer who has finished has only one "I'm done" button, *Release review*. Pressing it returns the task to "Needs reviewer" as if nobody had reviewed it. The holder cannot tell that the work was reviewed, or that they should finish it. The user decided (2026-11-26) that a finished review must be visible on the task, and that the **holder** sees it and presses Done. Gate 1 has not merged or shipped, so its contract can still change at no cost to any released client.

## Decision
1. **`Tasks.ReviewCompletedAt datetime(6) NULL`**, set by a new reviewer action *Finish review* (`PUT tasks/{id}/finish-review`, `ReviewTasks`, caller = current reviewer). The task stays in Review. It writes history `ReviewCompleted` (14) and a stored notification `ReviewCompleted` (5) to the holder in the same commit. Invariant: `ReviewCompletedAt != null ⇒ ReviewerId != null ∧ Status ∈ {Review, Done}`.
2. **Review→Done belongs to the holder once the review is finished.** The edge is declared in `TaskTransitions` as `ActorMustBeAssignee + RequiresReviewCompleted` and no longer `ActorMustNotBeAssignee`. The reviewer cannot mark Done. Review→InProgress (send back) stays reviewer-only, before or after Finish. Send back and reopen clear both `ReviewerId` and `ReviewCompletedAt`. Done keeps both.
3. **"Release review" is renamed "Step off review"** in copy and on the wire (route `step-off-review`, `Task.StepOffReview.*`, `canStepOffReview`, `TaskHistoryEvent.ReviewSteppedOff` keeping int 10). It clears both fields. Once a review is finished, the reviewer may not step off (use Send back). A Manager/Admin may step a reviewer off with a reason, finished or not; that is the only way to revoke an approval.
4. History names (actor, assignee, reviewer) are resolved as `displayName` when non-blank, else `userName`, in one batched lookup. `actorName` on `TaskHistoryRes` carries the same label.
5. Additive migration **M1c `AddTaskReviewCompletedAt`**. M1a is not edited.

## Consequences
- The trail separates the approval (`ReviewCompleted`, by the reviewer) from the completion (`StatusChanged → Done`, by the holder). F01 D5's separation of duties is now carried by Finish, not by the Done move.
- If the holder is deactivated after a review is finished, nobody can mark the task Done. The way out is that the reviewer sends it back and a Manager reassigns it. No force-Done (consistent with 0009).
- F09's `reviewWait` (Done − submit) now also includes the holder's delay between Finish and Done. The figures are unchanged for the same history; their meaning shifts. Later, Reports can split it into review turnaround (taken → `ReviewCompletedAt`) and completion lag (`ReviewCompletedAt` → Done) with no schema change.
- One new notification event; older clients show the generic "was updated" fallback.
- Gate 1 and Gate 1b (and frontend Parts A and A2) must ship in one PR, so no client ever sees the Gate 1-only contract.
- M1c is INSTANT on MySQL 8.4 (nullable column appended). Down drops the column and loses finished state, which is acceptable because the code it rolls back to has no finished state.

## Alternatives rejected
- **Keep the reviewer's direct Done (Gate 1).** The holder never learns the outcome. That is the defect that prompted this amendment.
- **Let both the reviewer and the holder mark Done.** Two paths to the same step make the trail ambiguous and add a race for no user benefit.
- **A `bool ReviewCompleted` column.** It loses *when*, which Reports would want.
- **A `ReviewState` enum column.** It duplicates `ReviewerId` (two sources of truth for "has a reviewer").
- **Derive "finished" from history.** That is a history read per Review card on every board load.
- **Amend M1a in place.** It means hand-editing M1a's code, M1a's and M2's Designer files and the model snapshot. Any database that already recorded M1a (`mydb_test` for certain; local `mydb` probably, because the live check ran the API with `AutoMigration=true`) would silently lack the column until it is dropped or rolled back.
- **Allow the reviewer to step off after finishing.** The holder has already been notified "you can mark it Done", and stepping off would silently withdraw that. Send back is the explicit, notified alternative.
- **A database CHECK constraint for the invariant.** Adding one to `Tasks` costs a table rebuild. The invariant is enforced in `TaskService` and covered by ACs.
