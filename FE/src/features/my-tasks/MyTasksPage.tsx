import { useState } from 'react'
import { Link } from 'react-router-dom'

import { describeError, describeErrorCode } from '../../api/errorMessages'
import type { TaskStatus, TaskSummary } from '../../api/types'
import { Avatar } from '../../shared/components/Avatar'
import { Button } from '../../shared/components/Button'
import { CardMoveAction } from '../../shared/components/CardMoveAction'
import { ComingSoon } from '../../shared/components/ComingSoon'
import { chipBase, DueChip, OverdueChip } from '../../shared/components/DueDateChips'
import { MoveToast } from '../../shared/components/MoveToast'
import { PriorityIcon } from '../../shared/components/PriorityIcon'
import { useAuthSession } from '../../shared/hooks/useAuthSession'
import { useBoardQuery } from '../../shared/hooks/useBoardQuery'
import { useComingSoon } from '../../shared/hooks/useComingSoon'
import { useFinishReviewMutation } from '../../shared/hooks/useFinishReviewMutation'
import { useMoveTaskMutation } from '../../shared/hooks/useMoveTaskMutation'
import { useReviewQueueListQuery } from '../../shared/hooks/useReviewQueueQuery'
import { useStepOffReviewMutation } from '../../shared/hooks/useStepOffReviewMutation'
import { useTakeReviewMutation } from '../../shared/hooks/useTakeReviewMutation'
import { useUsersQuery } from '../../shared/hooks/useUsersQuery'
import { moveButtonLabel } from '../../shared/lib/moveButtonLabel'
import { userLabel } from '../../shared/lib/userLabel'

import { useMyReviewsQuery } from './hooks/useMyReviewsQuery'

/** "Good morning"/"afternoon"/"evening" by the viewer's local clock — decorative copy only, not a server fact. */
function greetingWord(): string {
  const hour = new Date().getHours()
  if (hour < 12) return 'morning'
  if (hour < 18) return 'afternoon'
  return 'evening'
}

interface TaskRowProps {
  task: TaskSummary
  /** Set only for a Todo→InProgress "Start" row while the viewer is already at 3 in progress — disables the button and shows why (SPEC §5.8's "Frees up when one of your 3 moves to Review."), a client-side hint only; the server stays the real enforcer. */
  disabledReason?: string
  /** "Assigned to <name>" line, shown under the due chip — only the Review sections need it; the other groups already carry an avatar bubble and are always the viewer's own task. */
  assigneeLine?: string
  /**
   * A status chip (A1 — "Your reviews"/"Your work in review", SPEC §12.3)
   * shown alongside whatever action the row also offers, not in place of it:
   * a finished row's chip and its "Send back"/"Mark Done" button render
   * together.
   */
  statusChip?: string
  /** f11 "Ready for you to review" — every row in that queue has `canTakeReview: true`, so it's always this one plain button, never `CardMoveAction`'s menu. */
  takeReviewAction?: { pending: boolean; onClick: () => void }
  /** f11 "Your reviews", A1 — the reviewer's own finish, alongside whatever `moves` offers (Send back). Secondary, a row action (SPEC §12.3). */
  finishReviewAction?: { pending: boolean; onClick: () => void }
  /** f11 "Your reviews", A1 — the reviewer's own step-off, reason optional, no dialog, plain ghost button, no overflow menu (carried from Gate 1). Only ever rendered while `canStepOffReview` (i.e. before Finish — self step-off after finishing is `AlreadyFinished`). */
  stepOffReviewAction?: { pending: boolean; onClick: () => void }
  onMove: (taskId: number, toStatus: TaskStatus, version: string, taskTitle: string) => void
}

function TaskRow({ task, disabledReason, assigneeLine, statusChip, takeReviewAction, finishReviewAction, stepOffReviewAction, onMove }: TaskRowProps) {
  // F01 D10: never re-derive the transition table — only read `allowedTransitions`.
  // One legal move keeps the existing wide secondary button — every row
  // action sharing a label renders identically, never emphasised by row
  // position (bug fix, 2026-11-22: the first In progress row alone used to
  // render `primary`/filled while the identical-label rows below it stayed
  // secondary); more than one legal move reuses the Board card's own menu
  // (`CardMoveAction`, moved to `shared/components/` for this second use)
  // instead of a second popover. Post-A1, "Mark Done" (holder, finished) and
  // "Send back for rework" (reviewer) are themselves just the one legal move
  // for that caller — `moveButtonLabel` already picks their copy.
  const moves = task.allowedTransitions.filter((t) => t.operation === 'Move')
  const disabled = disabledReason !== undefined
  const usersQuery = useUsersQuery()
  const assigneeRoster = task.assignee === null ? null : (usersQuery.data?.find((user) => user.id === task.assignee!.id) ?? null)

  return (
    <div className="group flex flex-wrap items-center gap-[var(--space-3)] rounded-card-lg border border-border bg-surface p-[var(--space-3)]">
      <PriorityIcon priority={task.priority} />
      {task.assignee !== null && (
        <span aria-label={`Assigned to ${userLabel(assigneeRoster ?? task.assignee)}`}>
          <Avatar
            userId={task.assignee.id}
            name={userLabel(assigneeRoster ?? task.assignee)}
            avatarUrl={assigneeRoster?.avatarUrl ?? null}
            size={20}
          />
        </span>
      )}
      <div className="flex min-w-0 flex-1 flex-col">
        <Link to={`/tasks/${task.id}`} className="truncate font-medium text-text no-underline hover:underline">
          {task.title} <span className="font-mono text-[length:var(--font-size-2xs)] text-text-muted">#{task.id}</span>
        </Link>
        <span className="mt-[2px] flex flex-wrap gap-[var(--space-2)]">
          {task.isOverdue ? <OverdueChip dueDate={task.dueDate} /> : <DueChip dueDate={task.dueDate} />}
        </span>
        {assigneeLine !== undefined && (
          <span className="mt-[2px] text-[length:var(--font-size-xs)] text-text-muted">{assigneeLine}</span>
        )}
      </div>
      <div className="flex items-center gap-[var(--space-2)]">
        {statusChip !== undefined && (
          <span className={`${chipBase} border-transparent bg-warning-surface font-medium text-warning`}>{statusChip}</span>
        )}
        {takeReviewAction !== undefined && (
          <Button type="button" variant="secondary" loading={takeReviewAction.pending} onClick={takeReviewAction.onClick}>
            {takeReviewAction.pending ? 'Taking review…' : 'Take review'}
          </Button>
        )}
        {finishReviewAction !== undefined && (
          <Button type="button" variant="secondary" loading={finishReviewAction.pending} onClick={finishReviewAction.onClick}>
            {finishReviewAction.pending ? 'Finishing…' : 'Finish review'}
          </Button>
        )}
        {moves.length > 1 ? (
          <CardMoveAction
            taskId={task.id}
            taskTitle={task.title}
            taskStatus={task.status}
            moves={moves}
            onMove={(status) => onMove(task.id, status, task.version, task.title)}
          />
        ) : moves.length === 1 ? (
          <div className="flex flex-col items-end gap-[2px]">
            <Button
              type="button"
              disabled={disabled}
              title={disabledReason}
              onClick={() => onMove(task.id, moves[0].status, task.version, task.title)}
            >
              {moveButtonLabel(task.status, moves[0])}
            </Button>
            {disabledReason !== undefined && (
              <span className="max-w-[200px] text-right text-[length:var(--font-size-2xs)] text-text-muted">{disabledReason}</span>
            )}
          </div>
        ) : null}
        {stepOffReviewAction !== undefined && (
          <Button type="button" variant="ghost" size="sm" loading={stepOffReviewAction.pending} onClick={stepOffReviewAction.onClick}>
            {stepOffReviewAction.pending ? 'Stepping off…' : 'Step off review'}
          </Button>
        )}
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
export function MyTasksPage() {
  const { userId } = useAuthSession()
  const boardQuery = useBoardQuery()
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

  const reviewQueueListQuery = useReviewQueueListQuery()
  const myReviewsQuery = useMyReviewsQuery(userId)

  const me = usersQuery.data?.find((user) => user.id === userId) ?? null

  if (boardQuery.isPending) {
    return (
      <p className="text-[length:var(--font-size-sm)] text-text-muted" role="status">
        Loading your tasks…
      </p>
    )
  }

  if (boardQuery.isError) {
    return (
      <div
        className="flex flex-col items-start gap-[var(--space-3)] rounded-md border border-danger-border bg-danger-surface p-[var(--space-4)] text-danger"
        role="alert"
      >
        <p>{describeError(boardQuery.error)}</p>
        <Button type="button" onClick={() => boardQuery.refetch()}>
          Try again
        </Button>
      </div>
    )
  }

  const column = (status: TaskStatus) => boardQuery.data.columns.find((c) => c.status === status)
  const columnItems = (status: TaskStatus) => column(status)?.items ?? []
  const columnHasMore = (status: TaskStatus) => {
    const pagination = column(status)?.pagination
    return pagination !== null && pagination !== undefined && columnItems(status).length < pagination.totalItems
  }
  const mine = (items: TaskSummary[]) => items.filter((item) => item.assignee?.id === userId)

  const inProgress = mine(columnItems('InProgress'))
  const upNext = mine(columnItems('Todo'))
  // f11 SPEC §12.3: "Your work in review" is still read off the board cache
  // (the viewer's own Review tasks) — only "Ready for you to review" moved
  // to the server-paged review queue (`useReviewQueueListQuery`) and "Your
  // reviews" is a new, separate read (`useMyReviewsQuery`).
  const reviewYourWork = columnItems('Review').filter((item) => item.assignee?.id === userId)
  const reviewForYouItems = reviewQueueListQuery.data?.result ?? []
  const reviewForYouTotal = reviewQueueListQuery.data?.pagination?.totalItems ?? reviewForYouItems.length
  const reviewForYouTruncated = reviewForYouTotal > reviewForYouItems.length
  const myReviews = myReviewsQuery.data?.result ?? []
  // The board's own column page (BoardColumnPageSize = 50) may not hold every
  // active task team-wide — this page never auto-fetches more of it (SPEC.md
  // §10 point 9), so say so rather than silently showing a possibly-partial
  // list as if it were complete.
  const todoMayBeIncomplete = columnHasMore('Todo')

  function handleMove(taskId: number, toStatus: TaskStatus, version: string, taskTitle: string) {
    moveMutation.mutate({ taskId, toStatus, version, taskTitle })
  }

  return (
    // No hard `max-w` (layout fix, 2026-11-12 again) — the three sections
    // below go side by side at >=1100px (`min-[1100px]:grid-cols-3`) instead
    // of one narrow stretched column, so the width is actually used.
    <section className="mx-auto flex w-full max-w-[1680px] flex-col gap-[var(--space-5)]">
      <h1 className="m-0 text-[length:var(--font-size-xl)] font-semibold">My tasks</h1>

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
            This list may not be complete —{' '}
            <Link to="/board" className="text-accent-ink underline">
              see the full Todo column on the Board
            </Link>
            .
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
                  Showing the first {reviewForYouItems.length} of {reviewForYouTotal} —{' '}
                  <Link to="/board" className="text-accent-ink underline">
                    see all on Board
                  </Link>
                  .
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
                  // A1 (SPEC §12.3) — a finished row shows its own waiting
                  // chip and only Send back for rework (`moves`, already
                  // [InProgress] for a finished reviewer); an unfinished row
                  // gets Finish review + Step off review alongside it.
                  statusChip={task.reviewCompletedAt !== null ? `You finished this — waiting for ${holderLabel}` : undefined}
                  finishReviewAction={
                    task.canFinishReview
                      ? {
                          pending: finishReviewMutation.isPending && finishReviewMutation.variables?.taskId === task.id,
                          onClick: () => finishReviewMutation.mutate({ taskId: task.id, version: task.version }),
                        }
                      : undefined
                  }
                  stepOffReviewAction={
                    task.canStepOffReview
                      ? {
                          pending: stepOffReviewMutation.isPending && stepOffReviewMutation.variables?.taskId === task.id,
                          onClick: () => stepOffReviewMutation.mutate({ taskId: task.id, version: task.version }),
                        }
                      : undefined
                  }
                  onMove={handleMove}
                />
              )
            })
          )}
        </div>

        {/*
         * "Your work in review" — the viewer's own tasks, waiting on a
         * reviewer (f11 ADR 0009). No action button here: the viewer cannot
         * act on their own task in Review.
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
                      ? 'Waiting for a reviewer'
                      : task.reviewCompletedAt !== null
                        ? `Reviewed by ${reviewerLabel} — ready for Done`
                        : `In review by ${reviewerLabel}`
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
