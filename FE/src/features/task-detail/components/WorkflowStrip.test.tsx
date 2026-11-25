import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { WorkflowStrip } from './WorkflowStrip'

const noop = () => {}

afterEach(() => {
  cleanup()
})

/**
 * f11 R1/R3 — every button on the Workflow card is driven strictly by the
 * server's own flags (`canTakeReview`, `canReleaseReview`), combined with
 * `isCallerReviewer` to pick the reviewer's plain "Release review" over the
 * Manager/Admin dialog-opening "Release review…" (SPEC §12.1).
 */
describe('WorkflowStrip — review actions per flag combination (f11)', () => {
  it('shows "Take review" (primary) when canTakeReview is true, with its helper line', () => {
    render(
      <WorkflowStrip
        status="Review"
        moves={[]}
        reopen={undefined}
        onMove={noop}
        onReopenRequested={noop}
        showTakeOver={false}
        isTakeOverPending={false}
        onTakeOver={noop}
        canTakeReview={true}
        isTakeReviewPending={false}
        onTakeReview={noop}
        canReleaseReview={false}
        isCallerReviewer={false}
        isReleaseReviewPending={false}
        onReleaseReview={noop}
        onReleaseReviewRequested={noop}
        reviewerName={null}
      />,
    )

    expect(screen.getByRole('button', { name: /Take review/ })).not.toBeNull()
    expect(screen.getByText(/only one who can approve or send it back/)).not.toBeNull()
  })

  it('shows the reviewer’s own ghost "Release review" (no dialog) when canReleaseReview and isCallerReviewer', () => {
    render(
      <WorkflowStrip
        status="Review"
        moves={[{ status: 'Done', operation: 'Move', requiresReason: false, requiresTakeover: false }]}
        reopen={undefined}
        onMove={noop}
        onReopenRequested={noop}
        showTakeOver={false}
        isTakeOverPending={false}
        onTakeOver={noop}
        canTakeReview={false}
        isTakeReviewPending={false}
        onTakeReview={noop}
        canReleaseReview={true}
        isCallerReviewer={true}
        isReleaseReviewPending={false}
        onReleaseReview={noop}
        onReleaseReviewRequested={noop}
        reviewerName="Lan"
      />,
    )

    const button = screen.getByRole('button', { name: 'Release review' })
    expect(button).not.toBeNull()
    // Ghost, not secondary/primary.
    expect(button.className).toContain('bg-transparent')
  })

  it('shows the dialog-opening "Release review…" (secondary) for a Manager/Admin releasing someone else’s review', () => {
    const onReleaseReviewRequested = vi.fn()

    render(
      <WorkflowStrip
        status="Review"
        moves={[]}
        reopen={undefined}
        onMove={noop}
        onReopenRequested={noop}
        showTakeOver={false}
        isTakeOverPending={false}
        onTakeOver={noop}
        canTakeReview={false}
        isTakeReviewPending={false}
        onTakeReview={noop}
        canReleaseReview={true}
        isCallerReviewer={false}
        isReleaseReviewPending={false}
        onReleaseReview={noop}
        onReleaseReviewRequested={onReleaseReviewRequested}
        reviewerName="Lan"
      />,
    )

    const button = screen.getByRole('button', { name: 'Release review…' })
    button.click()
    expect(onReleaseReviewRequested).toHaveBeenCalledOnce()
  })

  it('shows "Waiting for {reviewer}" for the holder when a reviewer has taken it', () => {
    render(
      <WorkflowStrip
        status="Review"
        moves={[]}
        reopen={undefined}
        onMove={noop}
        onReopenRequested={noop}
        showTakeOver={false}
        isTakeOverPending={false}
        onTakeOver={noop}
        canTakeReview={false}
        isTakeReviewPending={false}
        onTakeReview={noop}
        canReleaseReview={false}
        isCallerReviewer={false}
        isReleaseReviewPending={false}
        onReleaseReview={noop}
        onReleaseReviewRequested={noop}
        reviewerName="Lan"
      />,
    )

    expect(screen.getByText('Waiting for Lan')).not.toBeNull()
  })

  it('shows "Waiting for someone to take the review" when nobody has taken it and the caller cannot', () => {
    render(
      <WorkflowStrip
        status="Review"
        moves={[]}
        reopen={undefined}
        onMove={noop}
        onReopenRequested={noop}
        showTakeOver={false}
        isTakeOverPending={false}
        onTakeOver={noop}
        canTakeReview={false}
        isTakeReviewPending={false}
        onTakeReview={noop}
        canReleaseReview={false}
        isCallerReviewer={false}
        isReleaseReviewPending={false}
        onReleaseReview={noop}
        onReleaseReviewRequested={noop}
        reviewerName={null}
      />,
    )

    expect(screen.getByText('Waiting for someone to take the review')).not.toBeNull()
  })
})
