import { useRef } from 'react'

import { Button } from '../../../shared/components/Button'
import { useDialogA11y } from '../../../shared/hooks/useDialogA11y'

interface DeleteTimeEntryDialogProps {
  isPending: boolean
  /** Copy for the last refused delete (already mapped from its error code), if any. */
  errorMessage: string | null
  onCancel: () => void
  onConfirm: () => void
}

/** Delete confirmation, `danger` style (SPEC §12.1). Focus starts on Cancel so Enter never deletes by accident. */
export function DeleteTimeEntryDialog({ isPending, errorMessage, onCancel, onConfirm }: DeleteTimeEntryDialogProps) {
  const cancelRef = useRef<HTMLButtonElement>(null)

  useDialogA11y(cancelRef, onCancel, isPending)

  return (
    <div
      className="fixed inset-0 z-[100] flex items-center justify-center bg-overlay p-[var(--space-4)]"
      onClick={() => !isPending && onCancel()}
    >
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="delete-time-entry-title"
        aria-describedby="delete-time-entry-body"
        className="flex w-full max-w-[440px] flex-col rounded-xl border border-border bg-surface-raised p-5 shadow-raised"
        onClick={(event) => event.stopPropagation()}
      >
        <h2 id="delete-time-entry-title" className="m-0 mb-4 text-[length:var(--font-size-dialog-title)] leading-6 font-semibold">
          Delete this entry?
        </h2>
        <p id="delete-time-entry-body" className="m-0 text-text-muted">
          It stays in the activity log.
        </p>
        {errorMessage !== null && (
          <p role="alert" className="m-0 mt-3 text-[length:var(--font-size-xs)] leading-4 text-danger">
            {errorMessage}
          </p>
        )}
        <div className="mt-[18px] flex justify-end gap-2">
          <Button type="button" ref={cancelRef} onClick={onCancel} disabled={isPending}>
            Cancel
          </Button>
          <Button type="button" variant="danger" loading={isPending} onClick={onConfirm}>
            Delete
          </Button>
        </div>
      </div>
    </div>
  )
}
