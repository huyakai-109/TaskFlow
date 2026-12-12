import { useRef, useState } from 'react'
import type { FormEvent } from 'react'

import { ApiError } from '../../../api/client'
import { describeErrorCode } from '../../../api/errorMessages'
import type { Project } from '../../../api/types'
import { Button } from '../../../shared/components/Button'
import { useDialogA11y } from '../../../shared/hooks/useDialogA11y'
import { fieldErrorMap } from '../../../shared/lib/fieldErrors'

import { useCreateProjectMutation } from '../hooks/useProjectMutations'

const NAME_MAX = 100
const DESCRIPTION_MAX = 1000

const inputClass =
  'w-full rounded-md border border-border bg-bg px-[var(--space-3)] py-[var(--space-2)] text-text [font:inherit] disabled:opacity-60'
const labelClass = 'flex items-baseline justify-between text-[length:var(--font-size-sm)] font-medium text-text-muted'

interface CreateProjectDialogProps {
  onClose: () => void
  onCreated: (project: Project) => void
}

/**
 * `POST projects` (f12 §3; approved mock `docs/design/mocks/f12-projects-mock.html`
 * section 3). Name 1..100 and description up to 1000, the same limits as the
 * server (R5). A server failure shows inline and keeps what was typed; a lost
 * connection keeps the dialog open too.
 */
export function CreateProjectDialog({ onClose, onCreated }: CreateProjectDialogProps) {
  const [name, setName] = useState('')
  const [description, setDescription] = useState('')
  const [formError, setFormError] = useState<string | null>(null)
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({})
  const nameRef = useRef<HTMLInputElement>(null)
  const dialogRef = useRef<HTMLFormElement>(null)
  const mutation = useCreateProjectMutation()
  useDialogA11y(nameRef, onClose, mutation.isPending, dialogRef)

  const trimmedName = name.trim()

  function handleSubmit(event: FormEvent) {
    event.preventDefault()

    if (trimmedName.length === 0 || mutation.isPending) {
      return
    }

    setFormError(null)
    setFieldErrors({})

    mutation.mutate(
      { name: trimmedName, description: description.trim().length === 0 ? null : description.trim() },
      {
        onSuccess: onCreated,
        onError: (error) => {
          if (error instanceof ApiError) {
            setFieldErrors(fieldErrorMap(error.validates))
            setFormError(describeErrorCode(error.errorCode))
            return
          }

          setFormError('Could not reach the server. Your text is kept; try again in a moment.')
        },
      },
    )
  }

  return (
    <div
      className="fixed inset-0 z-[100] flex items-center justify-center bg-overlay p-[var(--space-4)]"
      onClick={() => !mutation.isPending && onClose()}
    >
      <form
        ref={dialogRef}
        role="dialog"
        aria-modal="true"
        aria-labelledby="create-project-title"
        className="flex w-full max-w-[480px] flex-col gap-[var(--space-3)] rounded-xl bg-surface-raised p-[var(--space-5)] shadow-raised"
        onClick={(event) => event.stopPropagation()}
        onSubmit={handleSubmit}
      >
        <div>
          <h2 id="create-project-title" className="m-0 text-[length:var(--font-size-lg)] font-semibold">
            Create project
          </h2>
          <p className="m-0 mt-[var(--space-1)] text-[length:var(--font-size-sm)] text-text-muted">
            You will be its Manager and can add members afterwards.
          </p>
        </div>

        {formError !== null && (
          <p role="alert" className="m-0 text-[length:var(--font-size-sm)] text-danger">
            {formError}
          </p>
        )}

        <div className="flex flex-col gap-[var(--space-1)]">
          <label htmlFor="create-project-name" className={labelClass}>
            <span>Name</span>
            <span className="text-[length:var(--font-size-xs)] font-normal">
              {name.length} / {NAME_MAX}
            </span>
          </label>
          <input
            id="create-project-name"
            ref={nameRef}
            type="text"
            required
            maxLength={NAME_MAX}
            className={inputClass}
            value={name}
            disabled={mutation.isPending}
            aria-invalid={fieldErrors.name !== undefined || undefined}
            onChange={(event) => setName(event.target.value)}
          />
          {fieldErrors.name !== undefined && <p className="m-0 text-[length:var(--font-size-xs)] text-danger">{fieldErrors.name}</p>}
        </div>

        <div className="flex flex-col gap-[var(--space-1)]">
          <label htmlFor="create-project-description" className={labelClass}>
            <span>Description (optional)</span>
            <span className="text-[length:var(--font-size-xs)] font-normal">
              {description.length} / {DESCRIPTION_MAX}
            </span>
          </label>
          <textarea
            id="create-project-description"
            rows={3}
            maxLength={DESCRIPTION_MAX}
            placeholder="What is this project for?"
            className={inputClass}
            value={description}
            disabled={mutation.isPending}
            aria-invalid={fieldErrors.description !== undefined || undefined}
            onChange={(event) => setDescription(event.target.value)}
          />
          {fieldErrors.description !== undefined && (
            <p className="m-0 text-[length:var(--font-size-xs)] text-danger">{fieldErrors.description}</p>
          )}
        </div>

        <div className="flex justify-end gap-[var(--space-2)]">
          <Button type="button" onClick={onClose} disabled={mutation.isPending}>
            Cancel
          </Button>
          <Button type="submit" variant="primary" loading={mutation.isPending} disabled={trimmedName.length === 0}>
            {mutation.isPending ? 'Creating…' : 'Create project'}
          </Button>
        </div>
      </form>
    </div>
  )
}
