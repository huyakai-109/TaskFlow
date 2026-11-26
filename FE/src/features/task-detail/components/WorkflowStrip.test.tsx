import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'

import type { AllowedTransition } from '../../../api/types'

import { WorkflowStrip } from './WorkflowStrip'

const noop = () => {}

afterEach(() => {
  cleanup()
})

interface Flags {
  moves?: AllowedTransition[]
  reopen?: AllowedTransition
  showTakeOver?: boolean
  canTakeReview?: boolean
  canFinishReview?: boolean
  canStepOffReview?: boolean
  isCallerReviewer?: boolean
  isCallerHolder?: boolean
  isReviewFinished?: boolean
  reviewerName?: string | null
  holderName?: string | null
  status?: 'Backlog' | 'Todo' | 'InProgress' | 'Review' | 'Done'
}

function renderStrip(flags: Flags) {
  render(
    <WorkflowStrip
      status={flags.status ?? 'Review'}
      moves={flags.moves ?? []}
      reopen={flags.reopen}
      onMove={noop}
      onReopenRequested={noop}
      showTakeOver={flags.showTakeOver ?? false}
      isTakeOverPending={false}
      onTakeOver={noop}
      canTakeReview={flags.canTakeReview ?? false}
      isTakeReviewPending={false}
      onTakeReview={noop}
      canFinishReview={flags.canFinishReview ?? false}
      isFinishReviewPending={false}
      onFinishReview={noop}
      canStepOffReview={flags.canStepOffReview ?? false}
      isCallerReviewer={flags.isCallerReviewer ?? false}
      isCallerHolder={flags.isCallerHolder ?? false}
      isReviewFinished={flags.isReviewFinished ?? false}
      isStepOffReviewPending={false}
      onStepOffReview={noop}
      onStepOffReviewRequested={noop}
      reviewerName={flags.reviewerName ?? null}
      holderName={flags.holderName ?? null}
    />,
  )
}

function moveTo(status: AllowedTransition['status']): AllowedTransition {
  return { status, operation: 'Move', requiresReason: false, requiresTakeover: false }
}

/** Every `button` with the `primary`-variant look (`bg-accent`, not `border-border`/`bg-transparent`). */
function primaryButtons() {
  return screen.queryAllByRole('button').filter((button) => button.className.includes('bg-accent') && !button.className.includes('bg-accent-soft'))
}

/**
 * AC49 — exactly one `primary` button for every row of f11's per-actor flags
 * table (A1), plus the Backlog/Todo/InProgress holder states the table
 * doesn't cover. One-primary precedence: Take review > Finish review > the
 * forward move (Mark Done included — it's just the forward move out of
 * Review); Review→InProgress (send back) is the one backward move and never
 * gets `primary`; Step off is always `ghost`.
 */
describe('WorkflowStrip — one primary per surface (A1, SPEC §12 Amendment A1, AC49)', () => {
  it('no reviewer / holder: no primary, "Waiting for someone to take the review"', () => {
    renderStrip({ reviewerName: null })

    expect(primaryButtons()).toHaveLength(0)
    expect(screen.getByText('Waiting for someone to take the review')).not.toBeNull()
  })

  it('no reviewer / other or manager: Take review is the one primary', () => {
    renderStrip({ canTakeReview: true })

    const primary = primaryButtons()
    expect(primary).toHaveLength(1)
    expect(primary[0].textContent).toContain('Take review')
  })

  it('in review / reviewer (not finished): Finish review is the one primary; Send back is secondary; Step off is ghost', () => {
    renderStrip({
      canFinishReview: true,
      canStepOffReview: true,
      isCallerReviewer: true,
      moves: [moveTo('InProgress')],
      reviewerName: 'Lan',
      holderName: 'Huy',
    })

    const primary = primaryButtons()
    expect(primary).toHaveLength(1)
    expect(primary[0].textContent).toContain('Finish review')

    const sendBack = screen.getByRole('button', { name: 'Send back for rework' })
    expect(sendBack.className).not.toContain('bg-accent ')
    expect(sendBack.className).toContain('border-border')

    const stepOff = screen.getByRole('button', { name: 'Step off review' })
    expect(stepOff.className).toContain('bg-transparent')
  })

  it('in review / other Member: no primary, "In review by {name}"', () => {
    renderStrip({ reviewerName: 'Lan' })

    expect(primaryButtons()).toHaveLength(0)
    expect(screen.getByText('In review by Lan')).not.toBeNull()
  })

  it('in review / manager or admin (not reviewer): no primary, Step off review… is secondary', () => {
    renderStrip({ canStepOffReview: true, isCallerReviewer: false, reviewerName: 'Lan' })

    expect(primaryButtons()).toHaveLength(0)
    const stepOff = screen.getByRole('button', { name: 'Step off review…' })
    expect(stepOff.className).not.toContain('bg-accent ')
    expect(stepOff.className).toContain('border-border')
  })

  it('finished / holder: Mark Done is the one primary, with the "Reviewed by … you can mark it Done" line', () => {
    renderStrip({
      moves: [moveTo('Done')],
      isCallerHolder: true,
      isReviewFinished: true,
      reviewerName: 'Lan',
    })

    const primary = primaryButtons()
    expect(primary).toHaveLength(1)
    expect(primary[0].textContent).toContain('Mark Done')
    expect(screen.getByText('Reviewed by Lan — you can mark it Done')).not.toBeNull()
  })

  it('finished / reviewer: no primary (Send back only), with the "you finished this review" line', () => {
    renderStrip({
      moves: [moveTo('InProgress')],
      isCallerReviewer: true,
      isReviewFinished: true,
      reviewerName: 'Lan',
      holderName: 'Huy',
    })

    expect(primaryButtons()).toHaveLength(0)
    const sendBack = screen.getByRole('button', { name: 'Send back for rework' })
    expect(sendBack.className).not.toContain('bg-accent ')
    expect(screen.getByText('You finished this review — Huy can mark it Done.')).not.toBeNull()
    expect(screen.queryByRole('button', { name: 'Step off review' })).toBeNull()
  })

  it('finished / other Member: no primary, "Reviewed by {name}"', () => {
    renderStrip({ isReviewFinished: true, reviewerName: 'Lan' })

    expect(primaryButtons()).toHaveLength(0)
    expect(screen.getByText('Reviewed by Lan')).not.toBeNull()
  })

  it('finished / manager or admin (not reviewer): no primary, Step off review… is secondary', () => {
    renderStrip({ canStepOffReview: true, isCallerReviewer: false, isReviewFinished: true, reviewerName: 'Lan' })

    expect(primaryButtons()).toHaveLength(0)
    expect(screen.getByRole('button', { name: 'Step off review…' })).not.toBeNull()
  })

  it('Done, caller holds ReopenTasks: no primary, Reopen is offered (unchanged)', () => {
    renderStrip({ status: 'Done', reopen: { status: 'Review', operation: 'Reopen', requiresReason: true, requiresTakeover: false } })

    expect(primaryButtons()).toHaveLength(0)
    expect(screen.getByRole('button', { name: 'Reopen' })).not.toBeNull()
  })

  it('Backlog holder: the one forward move is primary (unchanged)', () => {
    renderStrip({ status: 'Backlog', moves: [moveTo('Todo')] })

    const primary = primaryButtons()
    expect(primary).toHaveLength(1)
    expect(primary[0].textContent).toContain('Move to Todo')
  })

  it('Todo holder: the one forward move ("Start") is primary (unchanged)', () => {
    renderStrip({ status: 'Todo', moves: [moveTo('InProgress')] })

    const primary = primaryButtons()
    expect(primary).toHaveLength(1)
    expect(primary[0].textContent).toContain('Start')
  })

  it('InProgress holder: the one forward move ("Submit for review") is primary (unchanged)', () => {
    renderStrip({ status: 'InProgress', moves: [moveTo('Review')] })

    const primary = primaryButtons()
    expect(primary).toHaveLength(1)
    expect(primary[0].textContent).toContain('Submit for review')
  })
})
