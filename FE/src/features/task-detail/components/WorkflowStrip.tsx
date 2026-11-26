import clsx from 'clsx'

import { BOARD_COLUMNS } from '../../../api/types'
import type { AllowedTransition, TaskStatus } from '../../../api/types'
import { Button } from '../../../shared/components/Button'
import { moveButtonLabel } from '../../../shared/lib/moveButtonLabel'
import { STATUS_LABELS } from '../../../shared/lib/statusLabels'

function CheckIcon() {
  return (
    <svg aria-hidden="true" width="12" height="12" viewBox="0 0 16 16">
      <path d="m3.5 8.2 3 3 6-6.2" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  )
}

function LockIcon() {
  return (
    <svg aria-hidden="true" width="12" height="12" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <rect x="3" y="7" width="10" height="7" rx="1.5" />
      <path d="M5.5 7V5a2.5 2.5 0 0 1 5 0v2" />
    </svg>
  )
}

const kbdClass = 'rounded-[5px] bg-[rgba(255,255,255,0.18)] px-[6px] py-[1px] font-mono text-[length:var(--font-size-2xs)] font-normal'

interface WorkflowStripProps {
  status: TaskStatus
  /** `allowedTransitions` already filtered to `operation === 'Move'` — every legal next step, not just one. */
  moves: AllowedTransition[]
  /** The `Done → Review` reopen edge, present only when the caller holds `ReopenTasks` (F01 D10). */
  reopen: AllowedTransition | undefined
  onMove: (toStatus: TaskStatus) => void
  onReopenRequested: () => void
  /** Revision R2 — `task.canTakeOver`, computed server-side (`shared/lib/taskActions.ts`'s `showTakeOver`). */
  showTakeOver: boolean
  isTakeOverPending: boolean
  onTakeOver: () => void
  /** f11 R1 — `task.canTakeReview`, server-side only, never re-derived. */
  canTakeReview: boolean
  isTakeReviewPending: boolean
  onTakeReview: () => void
  /** f11 R1a, A1 — `task.canFinishReview`: Review, caller = reviewer, not yet finished. */
  canFinishReview: boolean
  isFinishReviewPending: boolean
  onFinishReview: () => void
  /** f11 R3, A1 — `task.canStepOffReview` (renamed from `canReleaseReview`); `isCallerReviewer` picks the ghost (self, no dialog) over the dialog-opening secondary button. */
  canStepOffReview: boolean
  isCallerReviewer: boolean
  /** Whether the caller is the current assignee — drives the "Reviewed by … you can mark it Done" line, shown only to the holder (A1). */
  isCallerHolder: boolean
  /** `task.reviewCompletedAt !== null` (A1). */
  isReviewFinished: boolean
  isStepOffReviewPending: boolean
  onStepOffReview: () => void
  onStepOffReviewRequested: () => void
  /** The reviewer's display name — `null` when there is no reviewer yet. */
  reviewerName: string | null
  /** The holder's (current assignee's) display name, for the reviewer's "{holder} will be told…"/"…{holder} can mark it Done." lines (A1) — `null` when unassigned. */
  holderName: string | null
}

/**
 * The workflow stages plus the caller's legal actions. `docs/design/SPEC.md`'s
 * `TaskDetail.dc.html` draws exactly one next-step button because its sample
 * task is `InProgress`; `Review` legally offers at most one `Move` entry per
 * caller post-A1 (reviewer: send back; holder, once finished: Mark Done) —
 * every entry in `allowedTransitions` still gets its own button, D10's "show
 * only legal moves", not a narrower reading of the wireframe's single sample.
 *
 * One primary per surface (A1, `docs/design/SPEC.md` §12 "Amendment A1"):
 * Take review > Finish review > Mark Done > the forward move; every other
 * move is `secondary`; Step off is always `ghost`. "Mark Done" is itself the
 * forward move out of Review (not a separate case) — the only *backward*
 * move is Review→InProgress (send back), which never gets `primary`.
 */
export function WorkflowStrip({
  status,
  moves,
  reopen,
  onMove,
  onReopenRequested,
  showTakeOver,
  isTakeOverPending,
  onTakeOver,
  canTakeReview,
  isTakeReviewPending,
  onTakeReview,
  canFinishReview,
  isFinishReviewPending,
  onFinishReview,
  canStepOffReview,
  isCallerReviewer,
  isCallerHolder,
  isReviewFinished,
  isStepOffReviewPending,
  onStepOffReview,
  onStepOffReviewRequested,
  reviewerName,
  holderName,
}: WorkflowStripProps) {
  const currentIndex = BOARD_COLUMNS.indexOf(status)

  // A1 one-primary rule: Review→InProgress (send back) is the only backward
  // move and never gets `primary`; every other move is a "forward" move and
  // is the single `primary` button when nothing above it (Take/Finish
  // review) already claims that slot — this is how "Mark Done" ends up
  // `primary` without a dedicated flag: it's simply the forward move here.
  const isBackwardMove = (move: AllowedTransition) => status === 'Review' && move.status === 'InProgress'
  const primaryMoveIndex = canTakeReview || canFinishReview ? -1 : moves.findIndex((move) => !isBackwardMove(move))

  const noActionAvailable =
    moves.length === 0 && reopen === undefined && !showTakeOver && !canTakeReview && !canFinishReview && !canStepOffReview

  return (
    <section
      aria-labelledby="workflow-heading"
      className="flex flex-col gap-[var(--space-4)] rounded-xl border border-border bg-surface p-[var(--space-5)] shadow-card"
    >
      <h2 id="workflow-heading" className="text-[length:var(--font-size-sm)] font-semibold text-text-muted">
        Workflow
      </h2>
      <ol
        aria-label="Workflow stages"
        className="m-0 flex list-none flex-wrap items-center gap-[var(--space-2)] p-0 text-[length:var(--font-size-sm)]"
      >
        {BOARD_COLUMNS.map((stage, index) => (
          <li key={stage} className="flex items-center gap-[var(--space-2)]">
            {index > 0 && (
              <span aria-hidden="true" className="text-faint">
                —
              </span>
            )}
            <span
              aria-current={stage === status ? 'step' : undefined}
              className={clsx(
                'inline-flex min-h-6 items-center gap-[var(--space-2)] rounded-lg bg-column px-[var(--space-3)] text-text-muted',
                stage === status && 'bg-accent-soft font-semibold text-accent-ink',
                index > currentIndex && 'min-h-[26px] border border-dashed border-border-strong bg-transparent',
              )}
            >
              {index < currentIndex && <CheckIcon />}
              {STATUS_LABELS[stage]}
            </span>
          </li>
        ))}
      </ol>

      <div className="flex flex-wrap items-center gap-[var(--space-3)]">
        {moves.map((move, index) => (
          <Button
            key={move.status}
            type="button"
            variant={index === primaryMoveIndex ? 'primary' : 'secondary'}
            size="lg"
            onClick={() => onMove(move.status)}
          >
            {moveButtonLabel(status, move)}
            {/* `⌘↵` acts on this surface's one primary move (`docs/design/SPEC.md` §5.3/§6 point 7; §12 A1). */}
            {index === primaryMoveIndex && <kbd aria-hidden="true" className={kbdClass}>⌘↵</kbd>}
          </Button>
        ))}

        {reopen !== undefined && (
          <Button type="button" size="lg" onClick={onReopenRequested}>
            Reopen
          </Button>
        )}

        {/* Revision R2 (D11/D12): rendered strictly from `canTakeOver` — never inferred from role/status client-side. */}
        {showTakeOver && (
          <Button type="button" size="lg" loading={isTakeOverPending} onClick={onTakeOver}>
            {isTakeOverPending ? 'Taking over…' : 'Take over'}
          </Button>
        )}

        {/* f11 R1 — the screen's main action while in Review when nobody has taken it yet; `⌘↵` binds to it (`TaskDetailPage`'s keydown handler) exactly when it is this surface's one primary. */}
        {canTakeReview && (
          <Button type="button" variant="primary" size="lg" loading={isTakeReviewPending} onClick={onTakeReview}>
            {isTakeReviewPending ? 'Taking review…' : 'Take review'}
            <kbd aria-hidden="true" className={kbdClass}>⌘↵</kbd>
          </Button>
        )}

        {/* f11 R1a, A1 — the reviewer's main action once they hold the review and haven't finished yet. */}
        {canFinishReview && (
          <Button type="button" variant="primary" size="lg" loading={isFinishReviewPending} onClick={onFinishReview}>
            {isFinishReviewPending ? 'Finishing…' : 'Finish review'}
            <kbd aria-hidden="true" className={kbdClass}>⌘↵</kbd>
          </Button>
        )}

        {/* f11 R3, A1 — the reviewer's own step-off needs no reason and no dialog, before or after they finish (self step-off after finishing is `AlreadyFinished`, handled as a refusal elsewhere — use Send back instead); a Manager/Admin stepping someone else off always confirms with a required reason (`StepOffReviewDialog`). */}
        {canStepOffReview && isCallerReviewer && (
          <Button type="button" variant="ghost" size="lg" loading={isStepOffReviewPending} onClick={onStepOffReview}>
            {isStepOffReviewPending ? 'Stepping off…' : 'Step off review'}
          </Button>
        )}

        {canStepOffReview && !isCallerReviewer && (
          <Button type="button" variant="secondary" size="lg" onClick={onStepOffReviewRequested}>
            Step off review…
          </Button>
        )}

        {noActionAvailable && (
          <span className="flex items-center gap-[var(--space-2)] text-[length:var(--font-size-sm)] text-text-muted">
            {status === 'Done' && <LockIcon />}
            {status === 'Done'
              ? "This one's finished. If it needs more work, a manager can reopen it."
              : status === 'Review'
                ? // f11, A1 — anyone with no action of their own on this task sees
                  // who it's waiting on: the reviewer (while unfinished) or, once
                  // finished, the fact that it's been reviewed (the holder's own
                  // "you can mark it Done" line is shown separately below).
                  isReviewFinished
                  ? reviewerName !== null
                    ? `Reviewed by ${reviewerName}`
                    : 'This review is finished.'
                  : reviewerName !== null
                    ? `In review by ${reviewerName}`
                    : 'Waiting for someone to take the review'
                : 'No action available for you right now.'}
          </span>
        )}
      </div>

      {canTakeReview && (
        <p className="m-0 text-[length:var(--font-size-xs)] text-text-muted">
          You&rsquo;ll be the only one who can finish or send it back.
        </p>
      )}

      {canFinishReview && (
        <p className="m-0 text-[length:var(--font-size-xs)] text-text-muted">
          {holderName ?? 'The holder'} will be told they can mark it Done.
        </p>
      )}

      {isCallerReviewer && isReviewFinished && status === 'Review' && (
        <p className="m-0 text-[length:var(--font-size-xs)] text-text-muted">
          You finished this review — {holderName ?? 'the holder'} can mark it Done.
        </p>
      )}

      {isCallerHolder && isReviewFinished && status === 'Review' && (
        <p className="m-0 text-[length:var(--font-size-xs)] text-text-muted">
          Reviewed by {reviewerName ?? 'someone'} — you can mark it Done
        </p>
      )}

      {status !== 'Review' && moves.length === 1 && (
        <p className="m-0 text-[length:var(--font-size-xs)] text-text-muted">
          The only next step from {STATUS_LABELS[status]}.
          {status === 'InProgress' && ' Anyone other than you can send it back here for rework.'}
        </p>
      )}
    </section>
  )
}
