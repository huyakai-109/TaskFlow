# F11 — frontend-lead brief (Part A with backend Gate 1, Part B with backend Gate 2)

You are `frontend-lead`. Contract: `docs/features/f11-review-and-time-log.md` (approved 2026-11-25; Shapes, Error codes, R8a, R14–R16, ACs) · presentation: `docs/design/SPEC.md` §12 (§12.1–§12.6) · ADR 0009 · rules `.claude/rules/frontend.md`, `CLAUDE.md` UI conventions. Branch `feature/r3-review-logtime`; commit allowed, **never push**. Part A ships in the same PR as backend Gate 1, and Part B with Gate 2. Build against the contract; if the backend is not ready, mock at the `api/` layer in tests only.

## Rules for both parts
- One API client (`FE/src/api/client.ts`). Types declared once in `FE/src/api/types.ts`. Server error codes mapped in `FE/src/api/errorMessages.ts` with SPEC §12.1 copy (placeholders such as `{name}`/`{reviewer}`/`{date}` filled at the call site, the same way existing templated messages are).
- Layering is enforced by oxlint (`shared → features → app`; a feature never imports another feature). A hook used by two or more features lives in `FE/src/shared/hooks/`.
- Tokens only, light and dark. Shared `Button` (`FE/src/shared/components/Button.tsx`) with the variants SPEC §12 names. Dialogs use `useDialogA11y`. Status goes through the `MoveToast` live region. Text on every chip.
- Server flags drive actions (`canTakeReview`, `canReleaseReview`, `allowedTransitions`, `canLogWork`, `canLogReview`, `canEdit`, `canDelete`). Never re-derive them on the client.
- Mutations invalidate exactly what `useMoveTaskMutation` invalidates today (the `['board']` family and the task's detail key), plus history. `['board','review-queue']` sits under `['board']` on purpose.
- Verify: `npm --prefix FE run typecheck`, `lint`, `build`, `test`. Render each new surface at 390 / 768 / 1440 in light and dark (loading, empty, error, success). Anything not rendered → `NOT VERIFIED`.

---

## PART A — Review ownership + bell (with backend Gate 1; f11 AC1–AC22; SPEC §12.1 review parts, §12.2, §12.3, §12.4)

- **api**
  - `types.ts`: `TaskSummary`/`TaskDetail` + `reviewer: AssigneeRef | null`, `canTakeReview: boolean`, `canReleaseReview: boolean`. `NotificationEvent = 'ReturnedForRework' | 'Assigned' | 'Reopened' | 'ReviewTaken'` (unknown values tolerated). `Notification.reason: string | null`.
  - `tasks.ts`: `takeReview(id, version)`, `releaseReview(id, version, reason?)`. `getTaskPage` accepts `reviewQueue?: boolean`, `reviewerId?: number`.
  - `errorMessages.ts`: `Task.TakeReview.*`, `Task.ReleaseReview.*`, `Task.Move.ReviewerRequired`, `Task.Move.ActorNotReviewer` (SPEC §12.1 "Review codes").
- **shared/hooks**: `useTakeReviewMutation`, `useReleaseReviewMutation`, `useReviewQueueQuery` (`['board','review-queue']`, `reviewQueue=true&start=1&length=1`, `refetchInterval: 30_000`, enabled only with `ReviewTasks` via `useHasPermission`), and a list variant for My tasks (`length=5`, same key prefix).
- **task-detail**: `PropertiesPanel` gets a Reviewer row ("Needs a reviewer" chip; "(deactivated)" suffix). `WorkflowStrip` gets Take review (primary, `⌘↵`), Release review (ghost) for the reviewer, "Release review…" (secondary) for a Manager/Admin opening a new `ReleaseReviewDialog` (required reason ≤ 500 with counter), and the holder's waiting line.
- **board**: `TaskCard` shows the reviewer avatar with an eye badge and `aria-label`, the "Needs reviewer" chip (icon-only under 170px), and Take review in the card action when `canTakeReview`.
- **my-tasks**: "Ready for you to review" reads `useReviewQueue` list (first 5 + total; drop the "may not be complete" note for this section); new "Your reviews" section (`status=Review&reviewerId={me}`); "Your work in review" chip "Waiting for a reviewer" / "In review by {name}". Replace the subtitle at `MyTasksPage.tsx:281`.
- **notifications**: in `NotificationBell.tsx`:
  - replace the fixed text at ~line 297 with a `switch` on `event` (four texts + "“{title}” was updated" fallback; Reopened shows a muted "Reason: {reason}" line clamped to 2 lines);
  - add the pinned review-queue row above the list (not in the badge, no unread dot, links to `/my-tasks`);
  - update the empty states (§12.4);
  - update the doc comment at ~line 52.
  Keep main's existing list container (`max-h-[320px]`, `tabIndex={0}`, `listRef`) exactly as it is.
- **Tests (Vitest)**: bell text for each event plus an unknown event; pinned row shown/hidden by permission and count and never counted in the badge; WorkflowStrip actions per flag combination; ReleaseReviewDialog required reason and server `validates`; My tasks sections fed from the new queries.

## PART B — Time log (with backend Gate 2; f11 R8–R13, R8a, AC23–AC33; SPEC §12.1 Time log panel)

- **api**: `timeEntries.ts` (`getTimeEntries(taskId, start, length)`, `getTimeSummary(taskId)`, `createTimeEntry`, `updateTimeEntry`, `deleteTimeEntry(taskId, id, version)`); types `TimeEntry`, `TimeSummary`, `TimeEntryKind`; `errorMessages.ts` `TimeEntry.*` with SPEC §12.1 "Error copy".
- **task-detail/utils/duration.ts**: `parseDurationInput(text, limits)` per f11 **R8a** (returns `{ ok: true, minutes } | { ok: false, code }`, with `code` one of `Client.TimeEntry.Duration.{Required, Unparseable, OutOfRange, BareHoursTooLarge}`), `formatDuration(minutes)`, and the client copy for those four codes (SPEC §12.1). Client-only: never put them in `errorMessages.ts`. `duration.test.ts` covers **AC33** in full, including the 1..960 round trip.
- **task-detail/hooks**: `useTimeEntriesQuery` (paged 20, "Show more"), `useTimeSummaryQuery`, `useCreateTimeEntryMutation`, `useUpdateTimeEntryMutation`, `useDeleteTimeEntryMutation` (invalidate entries, summary and the task's history).
- **task-detail/components**:
  - `TimeLogPanel` (below Workflow, above Activity; totals line, "By person" list, entry list, empty state "No time logged yet.").
  - `TimeEntryDialog`, one component for **Log time** and **Edit time entry** (SPEC §12.1):
    - Kind segmented control, read-only chip in edit mode.
    - **one "Time spent" text input**, parsed with `parseDurationInput`; live "Logs {formatDuration}" line in an `aria-live="polite"` region; client errors on blur and submit, not while typing; submit blocked while invalid.
    - edit pre-fill `formatDuration(entry.minutes)`.
    - date `min`/`max` from `today`/`limits`/created date; note ≤ 500 with counter; request body sends integer `minutes` only.
  - Delete confirmation dialog (`danger`).
- **Tests**: AC33 (unit). Dialog: `1h30` submits `minutes: 90`; each client message renders under the field; a server `DailyLimitExceeded` keeps the input; edit pre-fills `1h 30m`. Panel totals render `0m` for zero; disabled kind shows its reason.
