import clsx from 'clsx'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'

import { describeError, describeErrorCode } from '../../api/errorMessages'
import type { TaskStatus, TaskSummary } from '../../api/types'
import { Avatar } from '../../shared/components/Avatar'
import { ProjectChip } from '../../shared/components/ProjectChip'
import { Button } from '../../shared/components/Button'
import { HomeTabs } from '../../shared/components/HomeTabs'
import { ComingSoon } from '../../shared/components/ComingSoon'
import { chipBase } from '../../shared/components/DueDateChips'
import { MoveToast } from '../../shared/components/MoveToast'
import type { OverflowMenuItem } from '../../shared/components/OverflowMenu'
import { OverflowMenu } from '../../shared/components/OverflowMenu'
import { useAuthSession } from '../../shared/hooks/useAuthSession'
import { useComingSoon } from '../../shared/hooks/useComingSoon'
import { useFinishReviewMutation } from '../../shared/hooks/useFinishReviewMutation'
import { useMoveTaskMutation } from '../../shared/hooks/useMoveTaskMutation'
import { useProjectsQuery } from '../../shared/hooks/useProjectsQuery'
import { useReviewQueueListQuery } from '../../shared/hooks/useReviewQueueQuery'
import { useStepOffReviewMutation } from '../../shared/hooks/useStepOffReviewMutation'
import { useTakeReviewMutation } from '../../shared/hooks/useTakeReviewMutation'
import { useUsersQuery } from '../../shared/hooks/useUsersQuery'
import { daysLate, dueDateFormatter, isToday, parseDueDate } from '../../shared/lib/dueDate'
import { moveButtonLabel } from '../../shared/lib/moveButtonLabel'
import { userLabel } from '../../shared/lib/userLabel'

import { useMyReviewsQuery } from './hooks/useMyReviewsQuery'
import { useMyTasksQuery } from './hooks/useMyTasksQuery'

/** "Good morning"/"afternoon"/"evening" by the viewer's local clock — decorative copy only, not a server fact. */
function greetingWord(): string {
  const hour = new Date().getHours()
  if (hour < 12) return 'morning'
  if (hour < 18) return 'afternoon'
  return 'evening'
}

/** The row's one due/overdue meta part — plain text per the approved mock (`docs/design/mocks/f11-ui-mock.html`), not the pill-styled `DueChip`/`OverdueChip` (those stay the Board card's own look). */
function dueMetaPart(task: TaskSummary) {
  if (task.isOverdue && task.dueDate !== null) {
    return <b className="font-medium text-overdue">Overdue {daysLate(task.dueDate)}d</b>
  }

  if (task.dueDate === null) {
    return null
  }

  return isToday(task.dueDate) ? 'Due today' : `Due ${dueDateFormatter.format(parseDueDate(task.dueDate))}`
}

interface StatusChip {
  text: string
  tone: 'warning' | 'success'
}

const statusChipToneClass: Record<StatusChip['tone'], string> = {
  warning: 'bg-warning-surface text-warning',
  success: 'bg-success-surface text-success',
}

interface TaskRowProps {
  task: TaskSummary
  /** Set only for a Todo→InProgress "Start" row while the viewer is already at 3 in progress — disables the button and shows why (SPEC §5.8's "Frees up when one of your 3 moves to Review."), a client-side hint only; the server stays the real enforcer. */
  disabledReason?: string
  /** "Assigned to <name>" meta part, joined with the due/overdue part by " · " — only the Review sections need it; the other groups already carry an avatar bubble and are always the viewer's own task. */
  assigneeLine?: string
  /** A status chip (A1 — "Your reviews"/"Your work in review", SPEC §12.3), shown alongside whatever action the row also offers, not in place of it. */
  statusChip?: StatusChip
  /** f11 "Ready for you to review" — every row in that queue has `canTakeReview: true`, so it's always this one plain primary button, never a menu. */
  takeReviewAction?: { pending: boolean; onClick: () => void }
  /**
   * f11 "Your reviews" only (SPEC §12.3, approved mock
   * `docs/design/mocks/f11-ui-mock.html`). When set, this row's own single
   * legal move ("Send back for rework") and `stepOff` both render inside one
   * `OverflowMenu` next to `finish`, never as their own buttons — the row
   * never grows past one primary action plus a "⋯". `finish` absent (a
   * finished row) still renders the menu with whatever items remain (Send
   * back only — Step off is never offered to a reviewer who already
   * finished, ADR 0010).
   */
  reviewerActions?: {
    finish?: { pending: boolean; onClick: () => void }
    stepOff?: { pending: boolean; onClick: () => void }
  }
  onMove: (taskId: number, toStatus: TaskStatus, version: string, taskTitle: string) => void
}

function TaskRow({ task, disabledReason, assigneeLine, statusChip, takeReviewAction, reviewerActions, onMove }: TaskRowProps) {
  // F01 D10: never re-derive the transition table — only read `allowedTransitions`.
  const moves = task.allowedTransitions.filter((t) => t.operation === 'Move')
  const disabled = disabledReason !== undefined
  const usersQuery = useUsersQuery()
  const assigneeRoster = task.assignee === null ? null : (usersQuery.data?.find((user) => user.id === task.assignee!.id) ?? null)
  const metaParts = [dueMetaPart(task), assigneeLine].filter(
    (part): part is NonNullable<typeof part> => part !== null && part !== undefined,
  )

  const overflowItems: OverflowMenuItem[] = []
  if (reviewerActions !== undefined && moves.length === 1) {
    overflowItems.push({
      key: 'send-back',
      label: moveButtonLabel(task.status, moves[0]),
      onSelect: () => onMove(task.id, moves[0].status, task.version, task.title),
    })
  }
  if (reviewerActions?.stepOff !== undefined) {
    overflowItems.push({ key: 'step-off', label: 'Step off review', onSelect: reviewerActions.stepOff.onClick })
  }

  return (
    // Approved mock (`docs/design/mocks/f11-ui-mock.html`): a 3-column grid
    // [avatar 32 | title+meta | actions] — replaces the earlier two-line
    // layout (that "fix" made every row tall and its text cramped). The
    // actions column is `auto`-sized and `justify-self-end`, never `flex-1`,
    // so it can never squeeze the title column — the original bug this
    // whole pass started from. Below `sm` (390, SPEC §12.6 "My tasks rows
    // put the buttons on their own line") the grid drops to 2 columns and
    // the actions cell spans both, moving to its own second row — the mock
    // itself targets a ~980px two-column layout, not a 390px phone, and a
    // single-line row at that width leaves too little room for a long title
    // next to even one action.
    <div className="grid grid-cols-[32px_minmax(0,1fr)] items-center gap-x-[var(--space-3)] gap-y-[var(--space-2)] rounded-card-lg border border-border bg-surface px-[var(--space-4)] py-[var(--space-3)] sm:grid-cols-[32px_minmax(0,1fr)_auto] sm:min-h-[64px]">
      {task.assignee !== null ? (
        <span aria-label={`Assigned to ${userLabel(assigneeRoster ?? task.assignee)}`}>
          <Avatar
            userId={task.assignee.id}
            name={userLabel(assigneeRoster ?? task.assignee)}
            avatarUrl={assigneeRoster?.avatarUrl ?? null}
            size={32}
          />
        </span>
      ) : (
        <span aria-hidden="true" />
      )}
      <div className="min-w-0">
        <div className="truncate text-[length:var(--font-size-sm)] font-semibold text-text">
          <Link to={`/tasks/${task.id}`} className="text-text no-underline hover:underline">
            {task.title}
          </Link>{' '}
          <span className="font-mono text-[length:var(--font-size-2xs)] font-normal text-text-muted">#{task.id}</span>
        </div>
        {metaParts.length > 0 && (
          <div className="mt-[var(--space-1)] truncate text-[length:var(--font-size-xs)] text-text-muted">
            {metaParts.map((part, index) => (
              <span key={index}>
                {index > 0 && (
                  <span aria-hidden="true" className="mx-[var(--space-1)] opacity-60">
                    ·
                  </span>
                )}
                {part}
              </span>
            ))}
          </div>
        )}
      </div>
      {/*
       * `flex-wrap` plus the chip's own `max-w-[220px] truncate` below: a
       * long status chip (`shrink-0` in `chipBase`, so it never gives width
       * back on its own) sitting next to a button could otherwise still
       * claim enough of the row's fixed width to squeeze the title column
       * to nothing — the same failure class this whole row redesign exists
       * to fix, just from the actions side instead of the old unbounded
       * one. Wrapping the rare chip+button combination onto its own second
       * line (the row's `min-height`, not a fixed height, allows it) keeps
       * the title column's width intact instead.
       */}
      <div className="col-span-2 row-start-2 flex max-w-full shrink-0 flex-wrap items-center justify-end gap-[var(--space-2)] justify-self-end sm:col-span-1 sm:col-start-3 sm:row-start-1 sm:max-w-[230px]">
        {task.projectName != null && <ProjectChip projectId={task.projectId} name={task.projectName} />}
        {statusChip !== undefined && (
          <span
            title={statusChip.text}
            className={clsx(chipBase, 'min-w-0 max-w-[210px] truncate border-transparent font-medium', statusChipToneClass[statusChip.tone])}
          >
            {statusChip.text}
          </span>
        )}
        {takeReviewAction !== undefined && (
          <Button type="button" variant="primary" className="whitespace-nowrap" loading={takeReviewAction.pending} onClick={takeReviewAction.onClick}>
            {takeReviewAction.pending ? 'Taking review…' : 'Take review'}
          </Button>
        )}
        {reviewerActions?.finish !== undefined && (
          <Button type="button" variant="primary" className="whitespace-nowrap" loading={reviewerActions.finish.pending} onClick={reviewerActions.finish.onClick}>
            {reviewerActions.finish.pending ? 'Finishing…' : 'Finish review'}
          </Button>
        )}
        {reviewerActions !== undefined ? (
          <OverflowMenu items={overflowItems} />
        ) : moves.length === 1 ? (
          <Button
            type="button"
            className="whitespace-nowrap"
            disabled={disabled}
            aria-label={disabledReason !== undefined ? `${moveButtonLabel(task.status, moves[0])} — ${disabledReason}` : undefined}
            title={disabledReason}
            onClick={() => onMove(task.id, moves[0].status, task.version, task.title)}
          >
            {moveButtonLabel(task.status, moves[0])}
          </Button>
        ) : null}
      </div>
    </div>
  )
}

/**
 * `docs/design/SPEC.md` §5.8. "Sent back by `<name>` for rework" was briefly
 * built (reopened 2026-11-11, then `docs/design/COMING-SOON.md` A11),
 * reading each visible "In progress" row's own history — but that is one
 * extra `GET /tasks/{id}/history` request per rendered row, an N+1 fetch
 * pattern (bounded to ≤3 rows by F02's cap, but still N+1, not a single
 * batched call). Reverted and reclassified **B5**: needs either a field
 * already on `TaskSummary`/the board response, or a batch endpoint, not a
 * per-row fetch — see COMING-SOON.md. "You finished N tasks this week"
 * stays out too (§10 point 6, COMING-SOON.md B2 — needs a dated aggregate
 * this branch doesn't add; its "Coming soon" stub is the footer strip
 * below). Reads the already-loaded board — no new endpoint for the task
 * lists themselves (§10 point 9); a per-user item beyond a column's first
 * `BoardColumnPageSize` (50) page would be missing, a documented
 * limitation, not something this page tries to paper over with its own
 * pagination.
 */
function MyTasksContent({ projectId }: { projectId: number | null }) {
  const { userId } = useAuthSession()
  const inProgressQuery = useMyTasksQuery('InProgress', userId, projectId)
  const todoQuery = useMyTasksQuery('Todo', userId, projectId)
  const reviewQuery = useMyTasksQuery('Review', userId, projectId)
  const usersQuery = useUsersQuery()
  const [toastMessage, setToastMessage] = useState<string | null>(null)
  const comingSoon = useComingSoon('Showing finished-this-week counts is coming soon.')

  const moveMutation = useMoveTaskMutation({
    onRefused: (code, _variables, message) => setToastMessage(describeErrorCode(code, message)),
  })

  const takeReviewMutation = useTakeReviewMutation({
    onRefused: (code) => setToastMessage(describeErrorCode(code)),
  })

  const finishReviewMutation = useFinishReviewMutation({
    onRefused: (code) => setToastMessage(describeErrorCode(code)),
  })

  const stepOffReviewMutation = useStepOffReviewMutation({
    onRefused: (code, message) => setToastMessage(describeErrorCode(code, message)),
  })

  const reviewQueueListQuery = useReviewQueueListQuery(projectId)
  const myReviewsQuery = useMyReviewsQuery(userId, projectId)

  const me = usersQuery.data?.find((user) => user.id === userId) ?? null

  const failedQuery = [inProgressQuery, todoQuery, reviewQuery].find((query) => query.isError)

  if (inProgressQuery.isPending || todoQuery.isPending || reviewQuery.isPending) {
    return (
      <p className="text-[length:var(--font-size-sm)] text-text-muted" role="status">
        Loading your tasks…
      </p>
    )
  }

  if (failedQuery !== undefined) {
    return (
      <div
        className="flex flex-col items-start gap-[var(--space-3)] rounded-md border border-danger-border bg-danger-surface p-[var(--space-4)] text-danger"
        role="alert"
      >
        <p>{describeError(failedQuery.error)}</p>
        <Button
          type="button"
          onClick={() => {
            void inProgressQuery.refetch()
            void todoQuery.refetch()
            void reviewQuery.refetch()
          }}
        >
          Try again
        </Button>
      </div>
    )
  }

  const inProgress = inProgressQuery.data?.result ?? []
  const upNext = todoQuery.data?.result ?? []
  // f11 SPEC §12.3: "Your work in review" is still read off the board cache
  // (the viewer's own Review tasks) — only "Ready for you to review" moved
  // to the server-paged review queue (`useReviewQueueListQuery`) and "Your
  // reviews" is a new, separate read (`useMyReviewsQuery`).
  const reviewYourWork = reviewQuery.data?.result ?? []
  const reviewForYouItems = reviewQueueListQuery.data?.result ?? []
  const reviewForYouTotal = reviewQueueListQuery.data?.pagination?.totalItems ?? reviewForYouItems.length
  const reviewForYouTruncated = reviewForYouTotal > reviewForYouItems.length
  const myReviews = myReviewsQuery.data?.result ?? []
  // The board's own column page (BoardColumnPageSize = 50) may not hold every
  // active task team-wide — this page never auto-fetches more of it (SPEC.md
  // §10 point 9), so say so rather than silently showing a possibly-partial
  // list as if it were complete.
  const todoTotal = todoQuery.data?.pagination?.totalItems ?? upNext.length
  const todoMayBeIncomplete = todoTotal > upNext.length

  function handleMove(taskId: number, toStatus: TaskStatus, version: string, taskTitle: string) {
    moveMutation.mutate({ taskId, toStatus, version, taskTitle })
  }

  return (
    // No hard `max-w` (layout fix, 2026-11-12 again) — the three sections
    // below go side by side at >=1100px (`min-[1100px]:grid-cols-3`) instead
    // of one narrow stretched column, so the width is actually used.
    <section className="mx-auto flex w-full max-w-[1680px] flex-col gap-[var(--space-5)]">
      <div className="flex flex-wrap items-center justify-between gap-[var(--space-3)] rounded-xl border border-border bg-surface p-[var(--space-4)] shadow-card">
        <p className="m-0 text-[length:var(--font-size-greeting)] font-semibold">
          Good {greetingWord()}{me !== null ? `, ${userLabel(me)}` : ''}
        </p>
        <div className="flex items-center gap-[var(--space-2)]">
          <div className="flex gap-[2px]" aria-hidden="true">
            {[0, 1, 2].map((i) => {
              const filled = i < Math.min(inProgress.length, 3)
              const full = inProgress.length >= 3
              return (
                <span
                  key={i}
                  className={`h-[6px] w-[14px] rounded-meter ${filled ? (full ? 'bg-danger' : 'bg-accent') : 'bg-meter-empty'}`}
                />
              )
            })}
          </div>
          <span className={inProgress.length >= 3 ? 'text-[length:var(--font-size-sm)] font-semibold text-overdue' : 'text-[length:var(--font-size-sm)] text-text-muted'}>
            {inProgress.length >= 3 ? 'Full' : `${inProgress.length} in progress`}
          </span>
        </div>
      </div>

      {/*
       * Three columns side by side at >=1100px wide, stacked below that
       * (layout fix, 2026-11-12 again) — each section's own cards keep their
       * existing `TaskRow` markup and behaviour unchanged.
       */}
      <div className="grid grid-cols-1 items-start gap-[var(--space-5)] min-[1100px]:grid-cols-3">
      <div className="flex flex-col gap-[var(--space-3)]">
        <h2 className="m-0 text-[length:var(--font-size-sm)] font-semibold text-text-muted">
          In progress <span className="font-normal">{inProgress.length}</span>
        </h2>
        {inProgress.length === 0 ? (
          <p className="m-0 rounded-card-lg border border-dashed border-dashed-border p-[var(--space-4)] text-[length:var(--font-size-sm)] text-text-muted">
            Nothing in progress.
          </p>
        ) : (
          inProgress.map((task) => <TaskRow key={task.id} task={task} onMove={handleMove} />)
        )}
      </div>

      <div className="flex flex-col gap-[var(--space-3)]">
        <h2 className="m-0 text-[length:var(--font-size-sm)] font-semibold text-text-muted">
          Up next <span className="font-normal">{upNext.length}</span>
        </h2>
        {todoMayBeIncomplete && (
          <p className="m-0 text-[length:var(--font-size-xs)] text-text-muted">
            Showing the first {upNext.length} of {todoTotal}.
          </p>
        )}
        {upNext.length === 0 ? (
          <p className="m-0 rounded-card-lg border border-dashed border-dashed-border p-[var(--space-4)] text-[length:var(--font-size-sm)] text-text-muted">
            Nothing queued up.
          </p>
        ) : (
          upNext.map((task) => (
            <TaskRow
              key={task.id}
              task={task}
              disabledReason={inProgress.length >= 3 ? 'Frees up when one of your 3 moves to Review.' : undefined}
              onMove={handleMove}
            />
          ))
        )}
      </div>

      <div className="flex flex-col gap-[var(--space-5)]">
        {/* "Ready for you to review" — f11 SPEC §12.3: the unclaimed review queue (`useReviewQueueListQuery`, server-paged), not a board-cache filter any more. */}
        <div className="flex flex-col gap-[var(--space-3)]">
          <div>
            <h2 className="m-0 text-[length:var(--font-size-sm)] font-semibold text-text-muted">
              Ready for you to review <span className="font-normal">{reviewForYouTotal}</span>
            </h2>
            <p className="m-0 mt-[2px] text-[length:var(--font-size-xs)] text-text-muted">Unclaimed reviews — take one and it&rsquo;s yours.</p>
          </div>
          {reviewQueueListQuery.isPending ? (
            <p className="m-0 text-[length:var(--font-size-sm)] text-text-muted" role="status">
              Loading…
            </p>
          ) : reviewQueueListQuery.isError ? (
            <p className="m-0 text-[length:var(--font-size-sm)] text-danger" role="alert">
              {describeError(reviewQueueListQuery.error)}
            </p>
          ) : reviewForYouItems.length === 0 ? (
            <p className="m-0 rounded-card-lg border border-dashed border-dashed-border p-[var(--space-4)] text-[length:var(--font-size-sm)] text-text-muted">
              Nothing to review right now.
            </p>
          ) : (
            <>
              {reviewForYouItems.map((task) => (
                <TaskRow
                  key={task.id}
                  task={task}
                  assigneeLine={
                    task.assignee !== null
                      ? `Assigned to ${userLabel(usersQuery.data?.find((user) => user.id === task.assignee!.id) ?? task.assignee)}`
                      : 'Unassigned'
                  }
                  takeReviewAction={{
                    pending: takeReviewMutation.isPending && takeReviewMutation.variables?.taskId === task.id,
                    onClick: () => takeReviewMutation.mutate({ taskId: task.id, version: task.version }),
                  }}
                  onMove={handleMove}
                />
              ))}
              {reviewForYouTruncated && (
                <p className="m-0 text-[length:var(--font-size-xs)] text-text-muted">
                  Showing the first {reviewForYouItems.length} of {reviewForYouTotal}. Open a project&rsquo;s board to see the rest.
                </p>
              )}
            </>
          )}
        </div>

        {/* "Your reviews" — f11 SPEC §12.3, new: the tasks the viewer themselves is reviewing (`useMyReviewsQuery`). */}
        <div className="flex flex-col gap-[var(--space-3)]">
          <h2 className="m-0 text-[length:var(--font-size-sm)] font-semibold text-text-muted">
            Your reviews <span className="font-normal">{myReviews.length}</span>
          </h2>
          {myReviewsQuery.isPending ? (
            <p className="m-0 text-[length:var(--font-size-sm)] text-text-muted" role="status">
              Loading…
            </p>
          ) : myReviewsQuery.isError ? (
            <p className="m-0 text-[length:var(--font-size-sm)] text-danger" role="alert">
              {describeError(myReviewsQuery.error)}
            </p>
          ) : myReviews.length === 0 ? (
            <p className="m-0 rounded-card-lg border border-dashed border-dashed-border p-[var(--space-4)] text-[length:var(--font-size-sm)] text-text-muted">
              You&rsquo;re not reviewing anything.
            </p>
          ) : (
            myReviews.map((task) => {
              const holderLabel =
                task.assignee !== null
                  ? userLabel(usersQuery.data?.find((user) => user.id === task.assignee!.id) ?? task.assignee)
                  : 'the holder'

              return (
                <TaskRow
                  key={task.id}
                  task={task}
                  assigneeLine={task.assignee !== null ? `Assigned to ${holderLabel}` : 'Unassigned'}
                  // A1 (SPEC §12.3) — a finished row shows its own success
                  // chip and only Send back for rework (in the overflow menu,
                  // `moves` already [InProgress] for a finished reviewer); an
                  // unfinished row gets Finish review (primary) + the same
                  // menu with Send back and Step off review (SPEC §12.3,
                  // approved mock).
                  statusChip={
                    task.reviewCompletedAt !== null
                      ? { text: `Finished · waiting for ${holderLabel}`, tone: 'success' }
                      : undefined
                  }
                  reviewerActions={{
                    finish: task.canFinishReview
                      ? {
                          pending: finishReviewMutation.isPending && finishReviewMutation.variables?.taskId === task.id,
                          onClick: () => finishReviewMutation.mutate({ taskId: task.id, version: task.version }),
                        }
                      : undefined,
                    stepOff: task.canStepOffReview
                      ? {
                          pending: stepOffReviewMutation.isPending && stepOffReviewMutation.variables?.taskId === task.id,
                          onClick: () => stepOffReviewMutation.mutate({ taskId: task.id, version: task.version }),
                        }
                      : undefined,
                  }}
                  onMove={handleMove}
                />
              )
            })
          )}
        </div>

        {/*
         * "Your work in review" — the viewer's own tasks, waiting on a
         * reviewer (f11 ADR 0009). No action button here except Mark Done
         * once finished: the viewer cannot otherwise act on their own task
         * in Review.
         */}
        <div className="flex flex-col gap-[var(--space-3)]">
          <h2 className="m-0 text-[length:var(--font-size-sm)] font-semibold text-text-muted">
            Your work in review <span className="font-normal">{reviewYourWork.length}</span>
          </h2>
          {reviewYourWork.length === 0 ? (
            <p className="m-0 rounded-card-lg border border-dashed border-dashed-border p-[var(--space-4)] text-[length:var(--font-size-sm)] text-text-muted">
              None of your work is waiting on a reviewer.
            </p>
          ) : (
            reviewYourWork.map((task) => {
              const reviewerLabel =
                task.reviewer !== null
                  ? userLabel(usersQuery.data?.find((user) => user.id === task.reviewer!.id) ?? task.reviewer)
                  : null

              return (
                <TaskRow
                  key={task.id}
                  task={task}
                  // A1 (SPEC §12.3) — three states; a finished row also gets
                  // Mark Done, the row's one legal move (`moves`, [Done]).
                  statusChip={
                    task.reviewer === null
                      ? { text: 'Waiting for a reviewer', tone: 'warning' }
                      : task.reviewCompletedAt !== null
                        ? { text: `Reviewed by ${reviewerLabel} — ready for Done`, tone: 'success' }
                        : { text: `In review by ${reviewerLabel}`, tone: 'warning' }
                  }
                  onMove={handleMove}
                />
              )
            })
          )}
        </div>
      </div>
      </div>

      <div className="flex items-center justify-between gap-[var(--space-3)] rounded-card-lg border border-border bg-surface p-[var(--space-3)] text-[length:var(--font-size-sm)] text-text-muted">
        <span>— tasks finished this week</span>
        <Button type="button" size="sm" aria-disabled="true" onClick={() => comingSoon.show()}>
          Show
        </Button>
      </div>

      {toastMessage !== null && <MoveToast message={toastMessage} onDismiss={() => setToastMessage(null)} />}
      {comingSoon.message !== null && <ComingSoon message={comingSoon.message} onDismiss={comingSoon.hide} />}
    </section>
  )
}

const chipClass = 'inline-flex min-h-[24px] cursor-pointer items-center rounded-pill px-[10px] text-[length:var(--font-size-xs)] leading-5 font-semibold whitespace-nowrap max-[600px]:min-h-11 max-[600px]:px-[14px]'

/**
 * The My tasks tab of the Home level (f12 approved shell mock
 * `docs/design/mocks/f12-projects-shell-mock.html`, section 4): my work across
 * every project of mine, with a project filter. "All projects" is the default;
 * a chip narrows every list to that project, kept in `?project=` so it
 * survives reload and can be linked. Each row carries the neutral project chip.
 * An id that is not one of my projects is ignored (shows all), never an error.
 */
export function MyTasksPage() {
  const projectsQuery = useProjectsQuery()
  const [searchParams, setSearchParams] = useSearchParams()
  const projects = projectsQuery.data ?? []
  const requested = Number(searchParams.get('project'))
  const projectId = projects.some((project) => project.id === requested) ? requested : null

  function select(id: number | null) {
    setSearchParams(id === null ? {} : { project: String(id) }, { replace: true })
  }

  return (
    <div className="mx-auto flex w-full max-w-[1680px] flex-col gap-[var(--space-4)]">
      <HomeTabs />

      {projects.length > 1 && (
        <div role="group" aria-label="Filter by project" className="flex flex-wrap gap-[var(--space-2)]">
          <button
            type="button"
            aria-pressed={projectId === null}
            className={clsx(chipClass, projectId === null ? 'border-0 bg-accent-soft text-accent-ink' : 'border border-border bg-surface-raised text-text-muted hover:text-text')}
            onClick={() => select(null)}
          >
            All projects
          </button>
          {projects.map((project) => (
            <button
              key={project.id}
              type="button"
              aria-pressed={projectId === project.id}
              className={clsx(chipClass, projectId === project.id ? 'border-0 bg-accent-soft text-accent-ink' : 'border border-border bg-surface-raised text-text-muted hover:text-text')}
              onClick={() => select(project.id)}
            >
              {project.name}
            </button>
          ))}
        </div>
      )}

      <MyTasksContent projectId={projectId} />
    </div>
  )
}
