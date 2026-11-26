import type { ReactNode } from 'react'

import type { TaskDetail, TaskPriority } from '../../../api/types'
import { Avatar } from '../../../shared/components/Avatar'
import { PriorityIcon } from '../../../shared/components/PriorityIcon'
import { useHasPermission } from '../../../shared/hooks/useHasPermission'
import { useUsersQuery } from '../../../shared/hooks/useUsersQuery'
import { STATUS_LABELS } from '../../../shared/lib/statusLabels'
import { userLabel } from '../../../shared/lib/userLabel'

const dateTimeFormatter = new Intl.DateTimeFormat('en', { day: 'numeric', month: 'short', year: 'numeric' })

function formatInstant(value: string): string {
  return dateTimeFormatter.format(new Date(value))
}

/** Text + icon, never colour alone (`frontend.md` §8) — the "Needs reviewer" chip. */
function WarningIcon() {
  return (
    <svg aria-hidden="true" width="12" height="12" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <path d="M8 1.5 1 14h14L8 1.5Z" />
      <path d="M8 6.5v3.2" />
      <circle cx="8" cy="12" r="0.2" fill="currentColor" stroke="none" />
    </svg>
  )
}

/** "In review by {name}" chip's icon (A1) — same eye shape as the board card's reviewer badge. */
function EyeIcon() {
  return (
    <svg aria-hidden="true" width="12" height="12" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <path d="M1 8s2.8-5 7-5 7 5 7 5-2.8 5-7 5-7-5-7-5Z" />
      <circle cx="8" cy="8" r="1.6" />
    </svg>
  )
}

/** "Reviewed by {name}" chip's icon (A1) — `--color-success-surface`/`--color-success`, never colour alone. */
function CheckIcon() {
  return (
    <svg aria-hidden="true" width="12" height="12" viewBox="0 0 16 16">
      <path d="m3.5 8.2 3 3 6-6.2" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  )
}

const labelClass = 'text-[length:var(--font-size-sm)] text-text-muted'
const selectOrDateInputClass =
  'min-h-9 rounded-sm border border-border bg-surface px-[var(--space-2)] text-[length:var(--font-size-sm)] text-text [font:inherit] disabled:opacity-60'
const linkButtonClass =
  'cursor-pointer border-0 bg-transparent text-[length:var(--font-size-sm)] text-accent-ink underline [font:inherit] disabled:cursor-not-allowed disabled:text-text-muted disabled:no-underline'
const pendingClass = 'text-[length:var(--font-size-xs)] text-text-muted'
const fieldErrorClass = 'm-0 text-[length:var(--font-size-xs)] text-danger'

interface PropertyRowProps {
  label: string
  htmlFor?: string
  children: ReactNode
}

function PropertyRow({ label, htmlFor, children }: PropertyRowProps) {
  return (
    <div className="grid min-h-10 grid-cols-[96px_minmax(0,1fr)] items-center gap-[var(--space-2)]">
      {htmlFor === undefined ? (
        <span className={labelClass}>{label}</span>
      ) : (
        <label htmlFor={htmlFor} className={labelClass}>
          {label}
        </label>
      )}
      <span className="flex flex-wrap items-center gap-[var(--space-2)] text-[length:var(--font-size-base)]">
        {children}
      </span>
    </div>
  )
}

const PRIORITIES: TaskPriority[] = ['Urgent', 'High', 'Normal']

interface PropertiesPanelProps {
  task: TaskDetail
  onEditPriority: (priority: TaskPriority) => void
  isPriorityPending: boolean
  priorityError: string | null
  onEditDueDate: (dueDate: string | null) => void
  isDueDatePending: boolean
  dueDateError: string | null
  onOpenAssigneePicker: () => void
  isAssigneePending: boolean
}

/**
 * The properties panel. A "Reviewer" row sits directly under Assignee
 * (f11 ADR 0009 — supersedes §10.1/F01 D5's "no reviewer role"; SPEC §12.1).
 *
 * Priority and due date are edited inline (`PUT …/priority`, `PUT …/due-date`);
 * assignee opens `AssigneePickerDialog` instead of an inline control, because
 * "Unassigned" plus a names list does not fit a one-line row as cleanly as a
 * dropdown does for priority — `docs/design/SPEC.md` does not say either way for this
 * screen's not-yet-designed controls, so this is a deliberate pick, not a
 * guess at a spec.
 */
export function PropertiesPanel({
  task,
  onEditPriority,
  isPriorityPending,
  priorityError,
  onEditDueDate,
  isDueDatePending,
  dueDateError,
  onOpenAssigneePicker,
  isAssigneePending,
}: PropertiesPanelProps) {
  const usersQuery = useUsersQuery()
  const createdByUser = usersQuery.data?.find((user) => user.id === task.createdBy) ?? null
  const createdByName = createdByUser === null ? null : userLabel(createdByUser)
  const assigneeId = task.assignee?.id
  const assigneeRoster = assigneeId === undefined ? null : (usersQuery.data?.find((user) => user.id === assigneeId) ?? null)
  const assigneeDisplayName = task.assignee === null ? null : userLabel(assigneeRoster ?? task.assignee)
  const reviewerId = task.reviewer?.id
  const reviewerRoster = reviewerId === undefined ? null : (usersQuery.data?.find((user) => user.id === reviewerId) ?? null)
  const reviewerDisplayName = task.reviewer === null ? null : userLabel(reviewerRoster ?? task.reviewer)
  const reviewerDeactivated = reviewerRoster?.isActive === false
  const canPlan = useHasPermission('PlanTasks')
  // Revision R2 (D12, A3): the assignee is locked while Review/Done for
  // every role — the picker is never opened for those statuses rather than
  // opened and then refused (`docs/design/SPEC.md` §10 point 17).
  const assignmentLocked = task.status === 'Review' || task.status === 'Done'

  return (
    <aside
      aria-label="Properties"
      className="flex min-w-[260px] max-w-[300px] flex-[1_1_300px] flex-col gap-[var(--space-1)] rounded-xl border border-border bg-side-panel p-[var(--space-5)]"
    >
      <PropertyRow label="Status">{STATUS_LABELS[task.status]}</PropertyRow>

      <PropertyRow label="Priority" htmlFor={canPlan ? 'pp-priority' : undefined}>
        {canPlan ? (
          <select
            id="pp-priority"
            className={selectOrDateInputClass}
            value={task.priority}
            disabled={isPriorityPending}
            onChange={(event) => onEditPriority(event.target.value as TaskPriority)}
          >
            {PRIORITIES.map((priority) => (
              <option key={priority} value={priority}>
                {priority}
              </option>
            ))}
          </select>
        ) : (
          <span className="inline-flex items-center gap-[var(--space-2)]">
            <PriorityIcon priority={task.priority} />
            {task.priority}
          </span>
        )}
        {isPriorityPending && (
          <span role="status" className={pendingClass}>
            Saving…
          </span>
        )}
      </PropertyRow>
      {priorityError !== null && (
        <p role="alert" className={fieldErrorClass}>
          {priorityError}
        </p>
      )}

      <PropertyRow label="Assignee">
        {task.assignee !== null && (
          <Avatar userId={task.assignee.id} name={assigneeDisplayName ?? task.assignee.userName} avatarUrl={assigneeRoster?.avatarUrl ?? null} size={20} />
        )}
        {assignmentLocked ? (
          <span className={pendingClass}>
            {assigneeDisplayName ?? 'Unassigned'} — locked while {STATUS_LABELS[task.status]}
          </span>
        ) : (
          <button type="button" className={linkButtonClass} disabled={isAssigneePending} onClick={onOpenAssigneePicker}>
            {assigneeDisplayName ?? 'Unassigned'}
          </button>
        )}
        {isAssigneePending && (
          <span role="status" className={pendingClass}>
            Saving…
          </span>
        )}
      </PropertyRow>

      <PropertyRow label="Reviewer">
        {task.reviewer !== null && (
          <Avatar userId={task.reviewer.id} name={reviewerDisplayName ?? task.reviewer.userName} avatarUrl={reviewerRoster?.avatarUrl ?? null} size={20} />
        )}
        {/*
         * Three states (A1, `docs/design/SPEC.md` §12.1 "Properties panel —
         * Reviewer row"): no reviewer → "Needs reviewer" (warning); a
         * reviewer who hasn't finished → "In review by {name}" (column);
         * `reviewCompletedAt` set → "Reviewed by {name}" (success). Text +
         * icon always, never colour alone (`frontend.md` §8).
         */}
        {task.reviewer !== null ? (
          task.reviewCompletedAt !== null ? (
            <span className="inline-flex items-center gap-[var(--space-1)] rounded-sm border border-success bg-success-surface px-[var(--space-2)] py-[2px] text-[length:var(--font-size-xs)] font-medium text-success">
              <CheckIcon />
              Reviewed by {reviewerDisplayName}
              {reviewerDeactivated && <span> (deactivated)</span>}
            </span>
          ) : (
            <span className="inline-flex items-center gap-[var(--space-1)] rounded-sm border border-transparent bg-column px-[var(--space-2)] py-[2px] text-[length:var(--font-size-xs)] font-medium text-text">
              <EyeIcon />
              In review by {reviewerDisplayName}
              {reviewerDeactivated && <span className={pendingClass}> (deactivated)</span>}
            </span>
          )
        ) : task.status === 'Review' ? (
          <span className="inline-flex items-center gap-[var(--space-1)] rounded-sm border border-transparent bg-warning-surface px-[var(--space-2)] py-[2px] text-[length:var(--font-size-xs)] font-medium text-warning">
            <WarningIcon />
            Needs reviewer
          </span>
        ) : (
          <span className={pendingClass}>—</span>
        )}
      </PropertyRow>

      <PropertyRow label="Due date" htmlFor={canPlan ? 'pp-due-date' : undefined}>
        {canPlan ? (
          <input
            id="pp-due-date"
            type="date"
            className={selectOrDateInputClass}
            value={task.dueDate ?? ''}
            disabled={isDueDatePending}
            onChange={(event) => onEditDueDate(event.target.value.length > 0 ? event.target.value : null)}
          />
        ) : (
          <span>{task.dueDate ?? 'No due date'}</span>
        )}
        {canPlan && task.dueDate !== null && (
          <button type="button" className={linkButtonClass} disabled={isDueDatePending} onClick={() => onEditDueDate(null)}>
            Clear
          </button>
        )}
        {task.isOverdue && <span className="font-semibold text-overdue">Overdue</span>}
        {isDueDatePending && (
          <span role="status" className={pendingClass}>
            Saving…
          </span>
        )}
      </PropertyRow>
      {task.isOverdue && canPlan && (
        <p className="m-0 text-[length:var(--font-size-xs)] text-text-muted">
          Moving the date into the future clears the overdue flag.
        </p>
      )}
      {dueDateError !== null && (
        <p role="alert" className={fieldErrorClass}>
          {dueDateError}
        </p>
      )}

      <PropertyRow label="Created">
        {formatInstant(task.createdAt)}
        {createdByName !== null && ` by ${createdByName}`}
      </PropertyRow>
      <PropertyRow label="Updated">{formatInstant(task.updatedAt)}</PropertyRow>
    </aside>
  )
}
