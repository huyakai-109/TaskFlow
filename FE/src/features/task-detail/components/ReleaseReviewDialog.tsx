import { useRef, useState } from 'react'
import type { FormEvent } from 'react'

import { Button } from '../../../shared/components/Button'
import { useDialogA11y } from '../../../shared/hooks/useDialogA11y'

interface ReleaseReviewDialogProps {
  /** Always set when this dialog opens — only rendered when `task.reviewer` is non-null (`canReleaseReview` implies a reviewer is set, f11 R3). */
  reviewerName: string
  isPending: boolean
  /** The server's own `Task.ReleaseReview.ReasonRequired` copy, shown under the field — every other refusal is a toast instead (`TaskDetailPage`). */
  errorMessage: string | null
  onCancel: () => void
  onSubmit: (reason: string) => void
}

const MAX_REASON_LENGTH = 500

/**
 * A Manager/Admin releasing someone else's review (f11 R3; SPEC §12.1) —
 * always requires a reason, unlike the reviewer's own plain "Release review"
 * button (`WorkflowStrip`, no dialog). Modelled on `ReopenDialog` (same
 * shape: required reason, counter, survives a failed submit) but uses
 * `useDialogA11y` instead of re-copying its hand-rolled focus management —
 * the brief's own instruction for this new dialog.
 */
export function ReleaseReviewDialog({ reviewerName, isPending, errorMessage, onCancel, onSubmit }: ReleaseReviewDialogProps) {
  const [reason, setReason] = useState('')
  const textareaRef = useRef<HTMLTextAreaElement>(null)

  useDialogA11y(textareaRef, onCancel, isPending)

  function handleSubmit(event: FormEvent) {
    event.preventDefault()
    const trimmed = reason.trim()

    if (trimmed.length === 0) {
      return
    }

    onSubmit(trimmed)
  }

  return (
    <div
      className="fixed inset-0 z-[100] flex items-center justify-center bg-overlay p-[var(--space-4)]"
      onClick={() => !isPending && onCancel()}
    >
      <form
        role="dialog"
        aria-modal="true"
        aria-labelledby="release-review-title"
        className="flex w-full max-w-[440px] flex-col gap-[var(--space-3)] rounded-xl bg-surface-raised p-[var(--space-5)] shadow-raised"
        onClick={(event) => event.stopPropagation()}
        onSubmit={handleSubmit}
      >
        <h2 id="release-review-title" className="text-[length:var(--font-size-lg)] font-semibold">
          Release {reviewerName}&rsquo;s review?
        </h2>
        <label className="text-[length:var(--font-size-sm)] font-medium" htmlFor="release-review-reason">
          Reason
        </label>
        <textarea
          id="release-review-reason"
          ref={textareaRef}
          className="min-h-[96px] resize-y rounded-md border border-border bg-surface p-[var(--space-3)] text-text [font:inherit]"
          value={reason}
          maxLength={MAX_REASON_LENGTH}
          required
          disabled={isPending}
          aria-invalid={errorMessage !== null || undefined}
          aria-describedby={errorMessage !== null ? 'release-review-reason-error' : undefined}
          onChange={(event) => setReason(event.target.value)}
        />
        <span className="self-end text-[length:var(--font-size-2xs)] text-text-muted">
          {reason.length}/{MAX_REASON_LENGTH}
        </span>
        {errorMessage !== null && (
          <p id="release-review-reason-error" role="alert" className="m-0 text-[length:var(--font-size-xs)] text-danger">
            {errorMessage}
          </p>
        )}
        <div className="flex gap-[var(--space-3)]">
          <Button type="submit" variant="primary" size="lg" loading={isPending} disabled={reason.trim().length === 0}>
            {isPending ? 'Releasing…' : 'Release review'}
          </Button>
          <Button type="button" size="lg" onClick={onCancel} disabled={isPending}>
            Cancel
          </Button>
        </div>
      </form>
    </div>
  )
}
