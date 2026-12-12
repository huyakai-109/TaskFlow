import { useRef, useState } from 'react'

import { ApiError } from '../../../api/client'
import { describeError, describeErrorCode } from '../../../api/errorMessages'
import type { ProjectMemberRemoved } from '../../../api/types'
import { Button } from '../../../shared/components/Button'
import { useDialogA11y } from '../../../shared/hooks/useDialogA11y'

import { useRemoveMemberMutation } from '../hooks/useProjectMutations'
import { useRemovalImpactQuery } from '../hooks/useRemovalImpactQuery'
import type { RemovalImpact } from '../hooks/useRemovalImpactQuery'

interface RemoveMemberDialogProps {
  projectId: number
  projectName: string
  /** The project's current `version` (every membership write carries it). */
  version: string
  member: { userId: number; label: string }
  /** The caller is removing themselves ("Leave project"). */
  isSelf: boolean
  onClose: () => void
  onRemoved: (result: ProjectMemberRemoved) => void
}

const plural = (count: number, one: string, many: string) => (count === 1 ? one : many)

/** The bullet list of what the removal cascade (f12 R11) will do, in the mock's wording. */
function impactLines(impact: RemovalImpact, who: string): string[] {
  const lines: string[] = []

  if (impact.unassigned > 0) {
    lines.push(`${impact.unassigned} ${plural(impact.unassigned, 'task becomes', 'tasks become')} unassigned (Backlog, Todo)`)
  }

  if (impact.inProgressToTodo > 0) {
    lines.push(`${impact.inProgressToTodo} ${plural(impact.inProgressToTodo, 'task in progress returns', 'tasks in progress return')} to Todo, unassigned`)
  }

  if (impact.reviewHeldToTodo > 0) {
    lines.push(
      `${impact.reviewHeldToTodo} ${plural(impact.reviewHeldToTodo, 'task', 'tasks')} ${who} ${plural(impact.reviewHeldToTodo, 'holds', 'hold')} in Review ${plural(impact.reviewHeldToTodo, 'returns', 'return')} to Todo, unassigned; any reviewer on ${plural(impact.reviewHeldToTodo, 'it is', 'them is')} released`,
    )
  }

  if (impact.reviewsReleased > 0) {
    lines.push(
      `${impact.reviewsReleased} ${plural(impact.reviewsReleased, 'review', 'reviews')} ${who} ${plural(impact.reviewsReleased, 'was', 'were')} doing ${plural(impact.reviewsReleased, 'is', 'are')} released; the ${plural(impact.reviewsReleased, 'task stays', 'tasks stay')} in Review and ${plural(impact.reviewsReleased, 'needs a new reviewer', 'need new reviewers')}`,
    )
  }

  return lines
}

/**
 * Confirmation before removing a member, or leaving (f12 §11; approved mock
 * `docs/design/mocks/f12-projects-mock.html` section 6). It says what will
 * happen to their work in this project before the click: the counts are read
 * with the existing task list (`useRemovalImpactQuery`) under the same rules
 * the server applies (R11). Remove stays disabled until those counts are in,
 * so the dialog never asks for confirmation it cannot back up. Work in other
 * projects is untouched.
 */
export function RemoveMemberDialog({ projectId, projectName, version, member, isSelf, onClose, onRemoved }: RemoveMemberDialogProps) {
  const impactQuery = useRemovalImpactQuery(projectId, member.userId)
  const mutation = useRemoveMemberMutation(projectId)
  const [errorMessage, setErrorMessage] = useState<string | null>(null)
  const cancelRef = useRef<HTMLButtonElement>(null)
  const dialogRef = useRef<HTMLDivElement>(null)
  useDialogA11y(cancelRef, onClose, mutation.isPending, dialogRef)

  const who = isSelf ? 'you' : member.label
  const lines = impactQuery.impact === null ? [] : impactLines(impactQuery.impact, isSelf ? 'you' : 'they')
  const title = isSelf ? `Leave ${projectName}?` : `Remove ${member.label} from ${projectName}?`

  function confirm() {
    setErrorMessage(null)
    mutation.mutate(
      { userId: member.userId, version },
      {
        onSuccess: onRemoved,
        onError: (error) => {
          if (error instanceof ApiError) {
            setErrorMessage(describeErrorCode(error.errorCode))
            return
          }

          setErrorMessage(describeError(error))
        },
      },
    )
  }

  return (
    <div
      className="fixed inset-0 z-[100] flex items-center justify-center bg-overlay p-[var(--space-4)]"
      onClick={() => !mutation.isPending && onClose()}
    >
      <div
        ref={dialogRef}
        role="alertdialog"
        aria-modal="true"
        aria-labelledby="remove-member-title"
        aria-describedby="remove-member-body"
        className="flex w-full max-w-[480px] flex-col gap-[var(--space-3)] rounded-xl bg-surface-raised p-[var(--space-5)] shadow-raised"
        onClick={(event) => event.stopPropagation()}
      >
        <h2 id="remove-member-title" className="m-0 text-[length:var(--font-size-lg)] font-semibold">
          {title}
        </h2>
        <div id="remove-member-body" className="flex flex-col gap-[var(--space-3)]">
          <p className="m-0 text-[length:var(--font-size-sm)] text-text-muted">
            {isSelf ? 'You' : member.label} will lose access to this project immediately. {isSelf ? 'Your' : 'Their'} tasks in other projects are not affected.
          </p>

          <div className="rounded-[10px] border border-border bg-surface px-[var(--space-3)] py-[10px] text-[length:var(--font-size-sm)]">
            <p className="m-0 font-semibold">Open work in this project</p>
            {impactQuery.isPending && (
              <p role="status" className="m-0 mt-[var(--space-1)] text-text-muted">
                Checking {isSelf ? 'your' : 'their'} open work…
              </p>
            )}
            {impactQuery.isError && (
              <div role="alert" className="mt-[var(--space-1)] flex flex-col items-start gap-[var(--space-2)] text-danger">
                <p className="m-0">Could not check {isSelf ? 'your' : 'their'} open work, so nothing was removed. {describeError(impactQuery.error)}</p>
                <Button type="button" size="sm" onClick={impactQuery.refetch}>
                  Try again
                </Button>
              </div>
            )}
            {impactQuery.impact !== null && lines.length === 0 && (
              <p className="m-0 mt-[var(--space-1)] text-text-muted">{isSelf ? 'You have' : 'They have'} no open work in this project to change.</p>
            )}
            {lines.length > 0 && (
              <ul className="m-0 mt-[var(--space-1)] list-disc pl-[18px]">
                {lines.map((line) => (
                  <li key={line} className="my-[2px]">
                    {line}
                  </li>
                ))}
              </ul>
            )}
            {impactQuery.impact !== null && (
              <p className="m-0 mt-[var(--space-2)] text-[length:var(--font-size-xs)] text-text-muted">
                Every change is written to each task&rsquo;s history. Done tasks and logged time stay.
              </p>
            )}
          </div>

          {errorMessage !== null && (
            <p role="alert" className="m-0 text-[length:var(--font-size-sm)] text-danger">
              {errorMessage}
            </p>
          )}
        </div>

        <div className="flex justify-end gap-[var(--space-2)]">
          <Button type="button" ref={cancelRef} onClick={onClose} disabled={mutation.isPending}>
            Cancel
          </Button>
          <Button type="button" variant="danger" loading={mutation.isPending} disabled={impactQuery.impact === null} onClick={confirm}>
            {isSelf ? 'Leave project' : `Remove ${who}`}
          </Button>
        </div>
      </div>
    </div>
  )
}
