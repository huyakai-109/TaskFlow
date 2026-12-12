import { useQuery } from '@tanstack/react-query'
import { useEffect, useId, useRef, useState } from 'react'
import type { FormEvent, KeyboardEvent } from 'react'

import { ApiError } from '../../../api/client'
import { describeError, describeErrorCode } from '../../../api/errorMessages'
import { getMemberCandidates } from '../../../api/projects'
import type { ProjectMember, ProjectRole } from '../../../api/types'
import { Avatar } from '../../../shared/components/Avatar'
import { Button } from '../../../shared/components/Button'
import { useDialogA11y } from '../../../shared/hooks/useDialogA11y'
import { userLabel } from '../../../shared/lib/userLabel'

import { useAddMemberMutation } from '../hooks/useProjectMutations'

/** The server's own bounds (`ProjectConstants`, f12 §3): search starts at 2 characters, 50 at most. */
const MIN_KEYWORD = 2
const MAX_KEYWORD = 50

interface AddMemberDialogProps {
  projectId: number
  version: string
  onClose: () => void
  onAdded: (member: ProjectMember) => void
}

/**
 * Add member picker (f12 §3, Q9; approved mock section 5). Search starts at 2
 * characters (debounced), the server returns at most 20 active non-Admin
 * people who are not members yet, and an ineligible person simply does not
 * appear. Each result shows avatar, `displayName ?? userName` and `@userName`
 * so two people with the same display name can be told apart. The role
 * defaults to Member. A combobox with a listbox: ArrowUp/ArrowDown move,
 * Enter adds the highlighted person, Escape cancels.
 */
export function AddMemberDialog({ projectId, version, onClose, onAdded }: AddMemberDialogProps) {
  const [text, setText] = useState('')
  const [keyword, setKeyword] = useState('')
  const [activeIndex, setActiveIndex] = useState(0)
  const [role, setRole] = useState<ProjectRole>('Member')
  const [errorMessage, setErrorMessage] = useState<string | null>(null)
  const inputRef = useRef<HTMLInputElement>(null)
  const dialogRef = useRef<HTMLFormElement>(null)
  const listId = useId()
  const mutation = useAddMemberMutation(projectId)
  useDialogA11y(inputRef, onClose, mutation.isPending, dialogRef)

  useEffect(() => {
    const trimmed = text.trim()
    const timer = window.setTimeout(() => setKeyword(trimmed.length >= MIN_KEYWORD ? trimmed : ''), 250)
    return () => window.clearTimeout(timer)
  }, [text])

  const candidatesQuery = useQuery({
    queryKey: ['project', projectId, 'candidates', keyword],
    queryFn: ({ signal }) => getMemberCandidates(projectId, keyword, signal),
    enabled: keyword !== '',
    staleTime: 0,
  })

  const candidates = keyword === '' ? [] : (candidatesQuery.data ?? [])
  const active = candidates[Math.min(activeIndex, Math.max(candidates.length - 1, 0))] ?? null
  const tooShort = text.trim().length < MIN_KEYWORD

  function add() {
    if (active === null || mutation.isPending) {
      return
    }

    setErrorMessage(null)
    mutation.mutate(
      { userId: active.id, role, version },
      {
        onSuccess: onAdded,
        onError: (error) => setErrorMessage(error instanceof ApiError ? describeErrorCode(error.errorCode) : describeError(error)),
      },
    )
  }

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    add()
  }

  function onInputKeyDown(event: KeyboardEvent<HTMLInputElement>) {
    if (candidates.length === 0) {
      return
    }

    if (event.key === 'ArrowDown') {
      event.preventDefault()
      setActiveIndex((index) => Math.min(index + 1, candidates.length - 1))
    } else if (event.key === 'ArrowUp') {
      event.preventDefault()
      setActiveIndex((index) => Math.max(index - 1, 0))
    }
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
        aria-labelledby="add-member-title"
        className="flex w-full max-w-[480px] flex-col gap-[var(--space-3)] rounded-xl bg-surface-raised p-[var(--space-5)] shadow-raised"
        onClick={(event) => event.stopPropagation()}
        onSubmit={onSubmit}
      >
        <h2 id="add-member-title" className="m-0 text-[length:var(--font-size-lg)] font-semibold">
          Add member
        </h2>

        <div className="flex flex-col gap-[var(--space-1)]">
          <label htmlFor="add-member-search" className="text-[length:var(--font-size-sm)] font-medium text-text-muted">
            Search by name or username
          </label>
          <input
            id="add-member-search"
            ref={inputRef}
            type="text"
            role="combobox"
            autoComplete="off"
            maxLength={MAX_KEYWORD}
            aria-expanded={candidates.length > 0}
            aria-controls={listId}
            aria-activedescendant={active !== null ? `${listId}-${active.id}` : undefined}
            className="w-full rounded-md border border-border bg-bg px-[var(--space-3)] py-[var(--space-2)] text-text [font:inherit] disabled:opacity-60"
            value={text}
            disabled={mutation.isPending}
            onChange={(event) => {
              setText(event.target.value)
              setActiveIndex(0)
            }}
            onKeyDown={onInputKeyDown}
          />
        </div>

        <div aria-live="polite" className="min-h-[20px] text-[length:var(--font-size-sm)] text-text-muted">
          {tooShort && `Type at least ${MIN_KEYWORD} characters.`}
          {!tooShort && (keyword === '' || candidatesQuery.isFetching) && 'Searching…'}
          {!tooShort && keyword !== '' && candidatesQuery.isError && <span className="text-danger">{describeError(candidatesQuery.error)}</span>}
          {!tooShort && keyword !== '' && candidatesQuery.isSuccess && !candidatesQuery.isFetching && candidates.length === 0 &&
            'No one matches. Only active people who are not members yet can be added.'}
        </div>

        {candidates.length > 0 && (
          <ul id={listId} role="listbox" aria-label="People to add" className="m-0 max-h-[240px] list-none overflow-y-auto rounded-[10px] border border-border bg-bg p-0">
            {candidates.map((candidate, index) => (
              <li
                key={candidate.id}
                id={`${listId}-${candidate.id}`}
                role="option"
                aria-selected={active?.id === candidate.id}
                className={`flex min-h-11 cursor-pointer items-center gap-[10px] px-[10px] py-[8px] ${index > 0 ? 'border-t border-border' : ''} ${active?.id === candidate.id ? 'bg-accent-soft' : 'hover:bg-column'}`}
                onClick={() => setActiveIndex(index)}
                onDoubleClick={add}
              >
                <Avatar userId={candidate.id} name={userLabel(candidate)} avatarUrl={candidate.avatarUrl} size={28} />
                <span className="flex min-w-0 flex-col">
                  <span className="truncate font-semibold">{userLabel(candidate)}</span>
                  <span className="text-[length:var(--font-size-xs)] leading-4 text-text-muted">@{candidate.userName}</span>
                </span>
              </li>
            ))}
          </ul>
        )}

        <div className="flex flex-col gap-[var(--space-1)]">
          <label htmlFor="add-member-role" className="text-[length:var(--font-size-sm)] font-medium text-text-muted">
            Role in this project
          </label>
          <select
            id="add-member-role"
            className="min-h-10 w-full max-w-[160px] rounded-md border border-border bg-bg px-[var(--space-2)] text-text [font:inherit] disabled:opacity-60"
            value={role}
            disabled={mutation.isPending}
            onChange={(event) => setRole(event.target.value as ProjectRole)}
          >
            <option value="Member">Member</option>
            <option value="Manager">Manager</option>
          </select>
        </div>

        {errorMessage !== null && (
          <p role="alert" className="m-0 text-[length:var(--font-size-sm)] text-danger">
            {errorMessage}
          </p>
        )}

        <div className="flex justify-end gap-[var(--space-2)]">
          <Button type="button" onClick={onClose} disabled={mutation.isPending}>
            Cancel
          </Button>
          <Button type="submit" variant="primary" loading={mutation.isPending} disabled={active === null}>
            {active === null ? 'Add member' : `Add ${userLabel(active)}`}
          </Button>
        </div>
      </form>
    </div>
  )
}
