# 0009 — Review ownership (ReviewerId) and manual time logging (TimeEntries); review requests derived, not fanned out

Status: **Proposed** (architect, 2026-11-23; awaiting the user's sign-off). Amends F01 D5 ("no separate reviewer role"), SPEC §10.1 / COMING-SOON C1 / round-2 B13 ("no reviewer field"), F06 D5 ("one event type"). Contract: [f11-review-and-time-log.md](../features/f11-review-and-time-log.md).

## Context
Today `Review → Done` and `Review → InProgress` are allowed to anyone with `MoveTasks` who is not the assignee (`TaskTransitions.Moves`, `TaskService.Move`), so nobody owns a review and nobody is recorded as its reviewer until the moment of the move. The user decided (2026-11-23) that a ticket in Review is *taken* by one non-holder who then owns the outcome, that board and task detail show who it is, and that both the holder and the reviewer log manual time (Work / Review) that later feeds F09 Reports. The bell must announce assignment, reopen and review-taken events, and announce waiting reviews without flooding.

## Decision
1. **`Tasks.ReviewerId bigint NULL`** (FK → Users, Restrict). Set only by *Take review*; non-null only in `Review`/`Done`; never equal to `AssigneeId` in `Review` (the assignment lock A3 keeps it that way). Cleared on `Review → InProgress` and on reopen `Done → Review`; kept on `Done` (records the approver). No backfill.
2. **Leaving Review requires `actor == ReviewerId`**, declared as a new `ActorMustBeReviewer` flag on the two Review edges in `TaskTransitions` (data, not scattered ifs). No role override for Done. Unsticking a review = *Release review* by the reviewer, or by a holder of `AssignAnyone` (Manager/Admin) with a mandatory reason.
3. **New permission `ReviewTasks`**, seeded to all three roles (Admin 18, Manager 1017, Member 2006). Gates *Take review* and the review queue. Move edges keep `MoveTasks`.
4. **Review requests are a query, not rows.** `GET /tasks?reviewQueue=true` (Review, no reviewer, holder ≠ caller, caller holds `ReviewTasks`) feeds the bell's pinned "waiting for review" row and My tasks. Zero fan-out, no de-duplication, auto-resolves.
5. **Three stored notification events** added to `TaskNotificationEvent` (Assigned 2, Reopened 3, ReviewTaken 4), written in the same commit as the change; never to the actor; never to an inactive recipient. `TaskNotifications.Reason varchar(500) NULL` carries the reopen reason (copied from the immutable history row).
6. **`TimeEntries` table** (soft delete, `Version` token), audited through five new `TaskHistoryEvent` values (ReviewTaken 9, ReviewReleased 10, TimeLogged 11, TimeEntryEdited 12, TimeEntryDeleted 13). Note text is stored in the history row's existing `Reason` (500). The per-user per-day cap is guarded by bumping `Users.ConcurrencyStamp` (ADR 0002 mechanism).

## Consequences
- **Breaking workflow change:** after deploy, an existing Review task cannot be moved out of Review until someone takes it. Existing Done tasks have `reviewer: null` (the UI falls back to `lastTransition.actor`).
- One more permission in every token; sessions get it at next refresh (≤ 15 min). Until then, *Take review* returns 403 for that session.
- Time logging bumps the user's Identity `ConcurrencyStamp`, so a profile/admin edit or a capacity move racing a time log for the same user gets its existing `…Conflict`. Accepted (rare, retryable).
- Adding the FK to `Tasks` (M1a) and creating `TimeEntries` (M1b) are additive and shipped as separate migrations, so each can be reversed alone. MySQL rebuilds `Tasks` (COPY) to add the FK, which takes seconds at board scale. Take a backup before applying (`database.md`).
- F09's calculator ignores unknown events (if/else chain); a regression test proves its figures are unchanged. Reports can later add an `effort` group from `TimeEntries` with no schema change.

## Alternatives rejected
- **Stored ReviewRequested rows per eligible user.** Requires N inserts on every submit and N updates on every take, and needs a new `ResolvedAt` column. It also takes FK S-locks on N Users rows inside a workflow commit, which could deadlock with capacity bumps of the same rows (R13 family). The derived query gives the same user-visible result with none of that.
- **Manager/Admin "force Done" without a reviewer.** It records an approval nobody actually owned. Release followed by take gives the same unblock with a truthful trail.
- **Reuse `MoveTasks` for review.** Zero migration, but there would be no way to stop a role from reviewing without also stopping it from moving its own work.
- **`TaskNotifications.TaskHistoryId` FK instead of `Reason`.** It would need the task domain's first navigation property, because EF does not propagate a generated id to an unrelated entity (ROADMAP R12).
- **Hard delete of time entries.** It breaks the house soft-delete convention, and Reports' "what was logged then" would rely on history parsing alone.
- **Time stored on TaskHistory only (no table).** Totals, edits and the daily cap would all mean parsing strings.
