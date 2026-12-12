import { useState } from 'react'
import type { FormEvent } from 'react'
import { Navigate } from 'react-router-dom'

import { ApiError } from '../../api/client'
import { describeError, describeErrorCode } from '../../api/errorMessages'
import type { Project } from '../../api/types'
import { Button } from '../../shared/components/Button'
import { useCurrentProject, useProjectPermission } from '../../shared/hooks/useCurrentProject'
import { fieldErrorMap } from '../../shared/lib/fieldErrors'

import { useUpdateProjectMutation } from './hooks/useProjectMutations'

const NAME_MAX = 100
const DESCRIPTION_MAX = 1000
const inputClass =
  'w-full rounded-md border border-border bg-bg px-[var(--space-3)] py-[var(--space-2)] text-text [font:inherit] disabled:opacity-60'
const labelClass = 'flex items-baseline justify-between text-[length:var(--font-size-sm)] font-medium text-text-muted'

/** Settings > General: rename and describe the project (the only project edit in F12, Q11). Manager only; a Member who types the URL lands on the Members list. */
export function ProjectGeneralPage() {
  const current = useCurrentProject()
  const canManage = useProjectPermission('ManageProjectMembers')

  if (current === null) {
    return null
  }

  if (!canManage) {
    return <Navigate to={`/projects/${current.projectId}/settings/members`} replace />
  }

  return <GeneralForm project={current.project} />
}

function GeneralForm({ project }: { project: Project }) {
  const [name, setName] = useState(project.name)
  const [description, setDescription] = useState(project.description ?? '')
  const [message, setMessage] = useState<{ tone: 'success' | 'error'; text: string } | null>(null)
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({})
  const mutation = useUpdateProjectMutation(project.id)
  const trimmedName = name.trim()
  const unchanged = trimmedName === project.name && description.trim() === (project.description ?? '')

  function onSubmit(event: FormEvent) {
    event.preventDefault()

    if (trimmedName.length === 0 || unchanged || mutation.isPending) {
      return
    }

    setMessage(null)
    setFieldErrors({})
    mutation.mutate(
      { name: trimmedName, description: description.trim().length === 0 ? null : description.trim(), version: project.version },
      {
        onSuccess: () => setMessage({ tone: 'success', text: 'Saved.' }),
        onError: (error) => {
          if (error instanceof ApiError) {
            setFieldErrors(fieldErrorMap(error.validates))
            setMessage({ tone: 'error', text: describeErrorCode(error.errorCode) })
            return
          }

          setMessage({ tone: 'error', text: describeError(error) })
        },
      },
    )
  }

  return (
    <form className="flex max-w-[560px] flex-col gap-[var(--space-3)]" onSubmit={onSubmit}>
      <div className="flex flex-col gap-[var(--space-1)]">
        <label htmlFor="project-name" className={labelClass}>
          <span>Name</span>
          <span className="text-[length:var(--font-size-xs)] font-normal">
            {name.length} / {NAME_MAX}
          </span>
        </label>
        <input id="project-name" type="text" required maxLength={NAME_MAX} className={inputClass} value={name} disabled={mutation.isPending} onChange={(event) => setName(event.target.value)} />
        {fieldErrors.name !== undefined && <p className="m-0 text-[length:var(--font-size-xs)] text-danger">{fieldErrors.name}</p>}
      </div>

      <div className="flex flex-col gap-[var(--space-1)]">
        <label htmlFor="project-description" className={labelClass}>
          <span>Description (optional)</span>
          <span className="text-[length:var(--font-size-xs)] font-normal">
            {description.length} / {DESCRIPTION_MAX}
          </span>
        </label>
        <textarea id="project-description" rows={4} maxLength={DESCRIPTION_MAX} className={inputClass} value={description} disabled={mutation.isPending} onChange={(event) => setDescription(event.target.value)} />
        {fieldErrors.description !== undefined && <p className="m-0 text-[length:var(--font-size-xs)] text-danger">{fieldErrors.description}</p>}
      </div>

      {message !== null && (
        <p role={message.tone === 'error' ? 'alert' : 'status'} className={message.tone === 'error' ? 'm-0 text-[length:var(--font-size-sm)] text-danger' : 'm-0 text-[length:var(--font-size-sm)] text-success'}>
          {message.text}
        </p>
      )}

      <div>
        <Button type="submit" variant="primary" loading={mutation.isPending} disabled={trimmedName.length === 0 || unchanged}>
          {mutation.isPending ? 'Saving…' : 'Save changes'}
        </Button>
      </div>
    </form>
  )
}
