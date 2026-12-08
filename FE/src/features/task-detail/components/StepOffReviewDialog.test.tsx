import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { StepOffReviewDialog } from './StepOffReviewDialog'

afterEach(() => {
  cleanup()
})

describe('StepOffReviewDialog (f11 R3, A1)', () => {
  it('blocks submit while the required reason is empty', () => {
    const onSubmit = vi.fn()

    render(
      <StepOffReviewDialog
        reviewerName="Lan"
        isFinished={false}
        isPending={false}
        errorMessage={null}
        onCancel={() => {}}
        onSubmit={onSubmit}
      />,
    )

    const submit = screen.getByRole('button', { name: 'Step off review' })
    expect(submit).toHaveProperty('disabled', true)

    fireEvent.click(submit)
    expect(onSubmit).not.toHaveBeenCalled()
  })

  it('submits the trimmed reason once typed', () => {
    const onSubmit = vi.fn()

    render(
      <StepOffReviewDialog
        reviewerName="Lan"
        isFinished={false}
        isPending={false}
        errorMessage={null}
        onCancel={() => {}}
        onSubmit={onSubmit}
      />,
    )

    fireEvent.change(screen.getByLabelText('Reason'), { target: { value: '  Found a regression  ' } })
    fireEvent.click(screen.getByRole('button', { name: 'Step off review' }))

    expect(onSubmit).toHaveBeenCalledWith('Found a regression')
  })

  it('shows the server’s `ReasonRequired` message under the field and keeps the input', () => {
    render(
      <StepOffReviewDialog
        reviewerName="Lan"
        isFinished={false}
        isPending={false}
        errorMessage="Give a reason."
        onCancel={() => {}}
        onSubmit={() => {}}
      />,
    )

    const message = screen.getByRole('alert')
    expect(message.textContent).toBe('Give a reason.')

    const textarea = screen.getByLabelText('Reason')
    expect(textarea.getAttribute('aria-invalid')).toBe('true')
    expect(textarea.getAttribute('aria-describedby')).toBe('step-off-review-reason-error')
  })

  it('titles the dialog with the reviewer’s name', () => {
    render(
      <StepOffReviewDialog
        reviewerName="Lan"
        isFinished={false}
        isPending={false}
        errorMessage={null}
        onCancel={() => {}}
        onSubmit={() => {}}
      />,
    )

    expect(screen.getByRole('heading', { name: 'Step Lan off this review?' })).not.toBeNull()
  })

  it('shows the extra "discarded" body line when the review is finished', () => {
    render(
      <StepOffReviewDialog
        reviewerName="Lan"
        isFinished={true}
        isPending={false}
        errorMessage={null}
        onCancel={() => {}}
        onSubmit={() => {}}
      />,
    )

    expect(
      screen.getByText('Their finished review will be discarded and the task will need a new reviewer.'),
    ).not.toBeNull()
  })

  it('does not show the "discarded" body line when the review is not finished', () => {
    render(
      <StepOffReviewDialog
        reviewerName="Lan"
        isFinished={false}
        isPending={false}
        errorMessage={null}
        onCancel={() => {}}
        onSubmit={() => {}}
      />,
    )

    expect(screen.queryByText(/will be discarded/)).toBeNull()
  })
})
