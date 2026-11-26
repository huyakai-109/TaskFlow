import clsx from 'clsx'
import type { KeyboardEvent } from 'react'

import { Avatar } from './Avatar'

/** Corner badge icon for the "in review" state — reused from the old chip design. */
function EyeIcon() {
  return (
    <svg aria-hidden="true" width="8" height="8" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
      <path d="M1 8s2.8-5 7-5 7 5 7 5-2.8 5-7 5-7-5-7-5Z" />
      <circle cx="8" cy="8" r="1.6" />
    </svg>
  )
}

/** Corner badge icon for the "needs a reviewer" state. */
function EyeOffIcon() {
  return (
    <svg aria-hidden="true" width="8" height="8" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
      <path d="M1 8s2.8-5 7-5c1.3 0 2.5.4 3.5 1M15 8s-2.8 5-7 5c-1.3 0-2.5-.4-3.5-1" />
      <path d="M2 2l12 12" />
    </svg>
  )
}

/** Corner badge icon for the "review finished" state. */
function CheckIcon() {
  return (
    <svg aria-hidden="true" width="8" height="8" viewBox="0 0 16 16">
      <path d="m3.5 8.2 3 3 6-6.2" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  )
}

export interface ReviewerAvatarUser {
  id: number
  name: string
  avatarUrl: string | null
  isDeactivated: boolean
}

interface ReviewerAvatarProps {
  /** `null` = the Review column task has no reviewer yet ("needs a reviewer" state). */
  reviewer: ReviewerAvatarUser | null
  /** A1 — `reviewCompletedAt !== null`. Ignored when `reviewer` is `null`. */
  isCompleted: boolean
  /** Default matches the assignee avatar on the board card (18px); the task-detail Properties panel passes 20 to match its own Assignee avatar — kept a prop, not hardcoded, same reasoning as `Avatar`'s own `size`. */
  size?: number
}

/**
 * Reviewer indicator — avatar ring + corner badge. Introduced for the board
 * card (f11 SPEC §12.2, revised 2026-11-26 — replaces the earlier text-chip
 * design, which read as too wordy and, at 1440px, collided with the card's
 * corner badge); moved to `shared/` 2026-11-26 for its second consumer, the
 * task-detail Properties panel (SPEC §12.1). Three states, same avatar slot,
 * nothing reflows:
 *
 *  - no reviewer       → empty dashed-ring slot, eye-off corner badge
 *  - reviewer, pending → reviewer's avatar, solid warning ring, eye corner badge
 *  - reviewer, done    → reviewer's avatar, solid success ring, check corner badge
 *
 * State is never colour alone: badge *shape* (eye / eye-off / check) and ring
 * *style* (dashed / solid) both change with it too, on top of the ring
 * colour — so dropping the colour (or a future edit that quietly removes one
 * of the other two signals) still leaves the state distinguishable.
 *
 * Accessible name + tooltip come from the same `aria-label` text, shown on
 * hover and keyboard focus. The tooltip itself copies Sidebar's
 * `CollapsedTooltip` CSS-only pattern (`group-hover`/`group-focus-visible`
 * opacity, no JS state) rather than importing it — `Sidebar.tsx` lives in
 * `app/`, and `frontend.md`'s `shared → features → app` import direction
 * forbids a feature importing from `app`. Esc dismissal (not needed by that
 * pattern, since a collapsed nav item never traps focus) is added here via a
 * one-line `onKeyDown` that blurs the trigger.
 */
export function ReviewerAvatar({ reviewer, isCompleted, size = 18 }: ReviewerAvatarProps) {
  const state: 'needsReviewer' | 'inReview' | 'reviewed' =
    reviewer === null ? 'needsReviewer' : isCompleted ? 'reviewed' : 'inReview'

  const label =
    state === 'needsReviewer'
      ? 'Needs a reviewer'
      : state === 'reviewed'
        ? `Review finished by ${reviewer!.name}${reviewer!.isDeactivated ? ' (deactivated)' : ''}`
        : `In review by ${reviewer!.name}${reviewer!.isDeactivated ? ' (deactivated)' : ''}`

  function handleKeyDown(event: KeyboardEvent<HTMLSpanElement>) {
    if (event.key === 'Escape') {
      event.currentTarget.blur()
    }
  }

  return (
    <span
      role="img"
      aria-label={label}
      tabIndex={0}
      onKeyDown={handleKeyDown}
      className="group relative inline-flex shrink-0 items-center justify-center rounded-full outline-none [transition:outline-offset_var(--transition-fast)]"
      style={{ width: size, height: size }}
    >
      {state === 'needsReviewer' ? (
        <span
          aria-hidden="true"
          className="block rounded-full outline-2 outline-offset-1 outline-dashed outline-text-muted"
          style={{ width: size, height: size }}
        />
      ) : (
        <span
          aria-hidden="true"
          className={clsx(
            'block rounded-full outline-2 outline-offset-1',
            state === 'reviewed' ? 'outline-success' : 'outline-warning',
          )}
        >
          <Avatar userId={reviewer!.id} name={reviewer!.name} avatarUrl={reviewer!.avatarUrl} size={size} />
        </span>
      )}
      <span
        aria-hidden="true"
        className={clsx(
          'absolute -right-[3px] -bottom-[3px] flex size-[11px] items-center justify-center rounded-pill ring-1 ring-border',
          state === 'reviewed' && 'bg-success-surface text-success',
          state === 'inReview' && 'bg-warning-surface text-warning',
          state === 'needsReviewer' && 'bg-surface text-text-muted',
        )}
      >
        {state === 'reviewed' ? <CheckIcon /> : state === 'inReview' ? <EyeIcon /> : <EyeOffIcon />}
      </span>
      <span
        role="tooltip"
        className="pointer-events-none absolute top-[calc(100%+6px)] left-1/2 z-20 -translate-x-1/2 rounded-control border border-border bg-surface-raised px-[var(--space-2)] py-[var(--space-1)] text-[length:var(--font-size-xs)] whitespace-nowrap text-text opacity-0 shadow-raised group-hover:opacity-100 group-focus-visible:opacity-100"
      >
        {label}
      </span>
    </span>
  )
}
