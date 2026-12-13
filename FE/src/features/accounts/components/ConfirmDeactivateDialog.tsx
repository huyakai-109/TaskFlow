import { useRef } from 'react'

import type { UserAdmin } from '../../../api/types'
import { Button } from '../../../shared/components/Button'
import { useDialogA11y } from '../../../shared/hooks/useDialogA11y'
import { userLabel } from '../../../shared/lib/userLabel'

interface ConfirmDeactivateDialogProps {
  account: UserAdmin
  onCancel: () => void
  onConfirm: () => void
}

/**
 * Shown only when the account is the only active Manager of one or more
 * projects (f12 §11, `soleManagerOfProjectCount`). Wording from the approved
 * mock `docs/design/mocks/f12-projects-mock.html` section 9. Admin is told a
 * count only: "project(s)", never a project name.
 */
export function ConfirmDeactivateDialog({ account, onCancel, onConfirm }: ConfirmDeactivateDialogProps) {
  const name = userLabel(account)
  const cancelRef = useRef<HTMLButtonElement>(null)
  const dialogRef = useRef<HTMLDivElement>(null)
  useDialogA11y(cancelRef, onCancel, false, dialogRef)

  return (
    <div className="fixed inset-0 z-[100] flex items-center justify-center bg-overlay p-[var(--space-4)]" onClick={onCancel}>
      <div
        ref={dialogRef}
        role="alertdialog"
        aria-modal="true"
        aria-labelledby="confirm-deactivate-title"
        aria-describedby="confirm-deactivate-body"
        className="flex w-full max-w-[480px] flex-col gap-[var(--space-3)] rounded-xl bg-surface-raised p-[var(--space-5)] shadow-raised"
        onClick={(event) => event.stopPropagation()}
      >
        <h2 id="confirm-deactivate-title" className="m-0 text-[length:var(--font-size-lg)] font-semibold">
          Deactivate {name}?
        </h2>
        <p id="confirm-deactivate-body" className="m-0 text-[length:var(--font-size-sm)] leading-[18px] text-text-muted">
          {name} is the only manager of {account.soleManagerOfProjectCount} project(s). If you deactivate this account, those projects keep working but nobody can manage their members or plan their work. To fix that later, reactivate {name}.
        </p>
        <div className="flex justify-end gap-[var(--space-2)]">
          <Button type="button" ref={cancelRef} onClick={onCancel}>
            Cancel
          </Button>
          <Button type="button" variant="danger" onClick={onConfirm}>
            Deactivate
          </Button>
        </div>
      </div>
    </div>
  )
}
