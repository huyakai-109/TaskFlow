import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { ReleaseReviewDialog } from './ReleaseReviewDialog'

afterEach(() => {
  cleanup()
})

describe('ReleaseReviewDialog (f11 R3)', () => {
  it('blocks submit while the required reason is empty', () => {
    const onSubmit = vi.fn()

    render(
      <ReleaseReviewDialog reviewerName="Lan" isPending={false} errorMessage={null} onCancel={() => {}} onSubmit={onSubmit} />,
    )

    const submit = screen.getByRole('button', { name: 'Release review' })
    expect(submit).toHaveProperty('disabled', true)

    fireEvent.click(submit)
    expect(onSubmit).not.toHaveBeenCalled()
  })

  it('submits the trimmed reason once typed', () => {
    const onSubmit = vi.fn()

    render(
      <ReleaseReviewDialog reviewerName="Lan" isPending={false} errorMessage={null} onCancel={() => {}} onSubmit={onSubmit} />,
    )

    fireEvent.change(screen.getByLabelText('Reason'), { target: { value: '  Found a regression  ' } })
    fireEvent.click(screen.getByRole('button', { name: 'Release review' }))

    expect(onSubmit).toHaveBeenCalledWith('Found a regression')
  })

  it('shows the server’s `ReasonRequired` message under the field and keeps the input', () => {
    render(
      <ReleaseReviewDialog
        reviewerName="Lan"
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
    expect(textarea.getAttribute('aria-describedby')).toBe('release-review-reason-error')
  })

  it('titles the dialog with the reviewer’s name', () => {
    render(
      <ReleaseReviewDialog reviewerName="Lan" isPending={false} errorMessage={null} onCancel={() => {}} onSubmit={() => {}} />,
    )

    expect(screen.getByRole('heading', { name: /Release Lan.s review\?/ })).not.toBeNull()
  })
})
