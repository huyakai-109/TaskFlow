import { useRef, useState } from 'react'
import type { FormEvent } from 'react'

import { Button } from '../../../shared/components/Button'
import { useDialogA11y } from '../../../shared/hooks/useDialogA11y'

interface StepOffReviewDialogProps {
  /** Always set when this dialog opens — only rendered when `task.reviewer` is non-null (`canStepOffReview` implies a reviewer is set, f11 R3). */
  reviewerName: string
  /** `task.reviewCompletedAt !== null` (A1) — shows the extra "discarded" body line. */
  isFinished: boolean
  isPending: boolean
  /** The server's own `Task.StepOffReview.ReasonRequired` copy, shown under the field — every other refusal is a toast instead (`TaskDetailPage`). */
  errorMessage: string | null
  onCancel: () => void
  onSubmit: (reason: string) => void
}

const MAX_REASON_LENGTH = 500

/**
 * A Manager/Admin stepping someone else's review off (f11 R3, A1 — renamed
 * from `ReleaseReviewDialog`/"Release review"; SPEC §12.1) — always requires
 * a reason, unlike the reviewer's own plain "Step off review" button
 * (`WorkflowStrip`, no dialog), and works whether the review is finished or
 * not (stepping off a finished review revokes the approval). Modelled on
 * `ReopenDialog` (same shape: required reason, counter, survives a failed
 * submit) but uses `useDialogA11y` instead of re-copying its hand-rolled
 * focus management.
 */
export function StepOffReviewDialog({ reviewerName, isFinished, isPending, errorMessage, onCancel, onSubmit }: StepOffReviewDialogProps) {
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
        aria-labelledby="step-off-review-title"
        className="flex w-full max-w-[440px] flex-col gap-[var(--space-3)] rounded-xl bg-surface-raised p-[var(--space-5)] shadow-raised"
        onClick={(event) => event.stopPropagation()}
        onSubmit={handleSubmit}
      >
        <h2 id="step-off-review-title" className="text-[length:var(--font-size-lg)] font-semibold">
          Step {reviewerName} off this review?
        </h2>
        {isFinished && (
          <p className="m-0 text-[length:var(--font-size-sm)] text-text-muted">
            Their finished review will be discarded and the task will need a new reviewer.
          </p>
        )}
        <label className="text-[length:var(--font-size-sm)] font-medium" htmlFor="step-off-review-reason">
          Reason
        </label>
        <textarea
          id="step-off-review-reason"
          ref={textareaRef}
          className="min-h-[96px] resize-y rounded-md border border-border bg-surface p-[var(--space-3)] text-text [font:inherit]"
          value={reason}
          maxLength={MAX_REASON_LENGTH}
          required
          disabled={isPending}
          aria-invalid={errorMessage !== null || undefined}
          aria-describedby={errorMessage !== null ? 'step-off-review-reason-error' : undefined}
          onChange={(event) => setReason(event.target.value)}
        />
        <span className="self-end text-[length:var(--font-size-2xs)] text-text-muted">
          {reason.length}/{MAX_REASON_LENGTH}
        </span>
        {errorMessage !== null && (
          <p id="step-off-review-reason-error" role="alert" className="m-0 text-[length:var(--font-size-xs)] text-danger">
            {errorMessage}
          </p>
        )}
        <div className="flex gap-[var(--space-3)]">
          <Button type="submit" variant="primary" size="lg" loading={isPending} disabled={reason.trim().length === 0}>
            {isPending ? 'Stepping off…' : 'Step off review'}
          </Button>
          <Button type="button" size="lg" onClick={onCancel} disabled={isPending}>
            Cancel
          </Button>
        </div>
      </form>
    </div>
  )
}
