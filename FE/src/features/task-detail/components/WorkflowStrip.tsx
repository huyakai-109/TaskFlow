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
  /** f11 R3 — `task.canReleaseReview`; `isCallerReviewer` picks the ghost (self, no dialog) over the dialog-opening secondary button. */
  canReleaseReview: boolean
  isCallerReviewer: boolean
  isReleaseReviewPending: boolean
  onReleaseReview: () => void
  onReleaseReviewRequested: () => void
  /** The reviewer's display name, for the holder's "Waiting for …" line — `null` when there is no reviewer yet. */
  reviewerName: string | null
}

/**
 * The workflow stages plus the caller's legal actions. `docs/design/SPEC.md`'s
 * `TaskDetail.dc.html` draws exactly one next-step button because its sample
 * task is `InProgress`; `Review` legally offers two to a non-assignee
 * (`Done` and back to `InProgress`), so every `Move` entry in
 * `allowedTransitions` gets its own button — D10's "show only legal moves",
 * not a narrower reading of the wireframe's single sample.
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
  canReleaseReview,
  isCallerReviewer,
  isReleaseReviewPending,
  onReleaseReview,
  onReleaseReviewRequested,
  reviewerName,
}: WorkflowStripProps) {
  const currentIndex = BOARD_COLUMNS.indexOf(status)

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
          <Button key={move.status} type="button" variant="primary" size="lg" onClick={() => onMove(move.status)}>
            {moveButtonLabel(status, move)}
            {/* `⌘↵` acts on the first allowed move (`docs/design/SPEC.md` §5.3/§6 point 7, built 2026-11-11). */}
            {index === 0 && (
              <kbd
                aria-hidden="true"
                className="rounded-[5px] bg-[rgba(255,255,255,0.18)] px-[6px] py-[1px] font-mono text-[length:var(--font-size-2xs)] font-normal"
              >
                ⌘↵
              </kbd>
            )}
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

        {/* f11 R1 — the screen's main action while in Review when nobody has taken it yet; `⌘↵` binds to it (`TaskDetailPage`'s keydown handler) exactly when there is no `Move` entry to bind to instead. */}
        {canTakeReview && (
          <Button type="button" variant="primary" size="lg" loading={isTakeReviewPending} onClick={onTakeReview}>
            {isTakeReviewPending ? 'Taking review…' : 'Take review'}
            {moves.length === 0 && (
              <kbd
                aria-hidden="true"
                className="rounded-[5px] bg-[rgba(255,255,255,0.18)] px-[6px] py-[1px] font-mono text-[length:var(--font-size-2xs)] font-normal"
              >
                ⌘↵
              </kbd>
            )}
          </Button>
        )}

        {/* f11 R3 — the reviewer's own release needs no reason and no dialog; a Manager/Admin releasing someone else's always confirms with a required reason (`ReleaseReviewDialog`). */}
        {canReleaseReview && isCallerReviewer && (
          <Button type="button" variant="ghost" size="lg" loading={isReleaseReviewPending} onClick={onReleaseReview}>
            {isReleaseReviewPending ? 'Releasing…' : 'Release review'}
          </Button>
        )}

        {canReleaseReview && !isCallerReviewer && (
          <Button type="button" variant="secondary" size="lg" onClick={onReleaseReviewRequested}>
            Release review…
          </Button>
        )}

        {moves.length === 0 && reopen === undefined && !showTakeOver && !canTakeReview && !canReleaseReview && (
          <span className="flex items-center gap-[var(--space-2)] text-[length:var(--font-size-sm)] text-text-muted">
            {status === 'Done' && <LockIcon />}
            {status === 'Done'
              ? "This one's finished. If it needs more work, a manager can reopen it."
              : status === 'Review'
                ? // f11 — the holder (and anyone else with no action here) sees who
                  // it's waiting on, replacing the old reviewer-less wording.
                  reviewerName !== null
                  ? `Waiting for ${reviewerName}`
                  : 'Waiting for someone to take the review'
                : 'No action available for you right now.'}
          </span>
        )}
      </div>

      {canTakeReview && (
        <p className="m-0 text-[length:var(--font-size-xs)] text-text-muted">
          You&rsquo;ll be the only one who can approve or send it back.
        </p>
      )}

      {moves.length === 1 && (
        <p className="m-0 text-[length:var(--font-size-xs)] text-text-muted">
          The only next step from {STATUS_LABELS[status]}.
          {status === 'InProgress' && ' Anyone other than you can send it back here for rework.'}
        </p>
      )}
    </section>
  )
}
