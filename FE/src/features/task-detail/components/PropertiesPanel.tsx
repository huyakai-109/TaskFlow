import clsx from 'clsx'
import type { ReactNode } from 'react'

import type { TaskDetail, TaskPriority } from '../../../api/types'
import { Avatar } from '../../../shared/components/Avatar'
import { PriorityIcon } from '../../../shared/components/PriorityIcon'
import { ReviewerAvatar } from '../../../shared/components/ReviewerAvatar'
import { useHasPermission } from '../../../shared/hooks/useHasPermission'
import { useUsersQuery } from '../../../shared/hooks/useUsersQuery'
import { STATUS_LABELS } from '../../../shared/lib/statusLabels'
import { userLabel } from '../../../shared/lib/userLabel'

const dateTimeFormatter = new Intl.DateTimeFormat('en', { day: 'numeric', month: 'short', year: 'numeric' })

function formatInstant(value: string): string {
  return dateTimeFormatter.format(new Date(value))
}

/** Assignee row's "locked while {status}" hint — icon, not text, keeps the row one line (R3). */
function LockIcon() {
  return (
    <svg aria-hidden="true" width="12" height="12" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <rect x="3" y="7" width="10" height="7" rx="1.5" />
      <path d="M5.5 7V5a2.5 2.5 0 0 1 5 0v2" />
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
      {/*
       * R3 (2026-11-26): one line per row, never wrapped — `flex-wrap` here
       * used to be the direct cause of the Assignee/Reviewer rows breaking
       * onto several lines next to an avatar sitting alone on its own line.
       * Only the row's own text may truncate (each row's content decides
       * where); the row itself never grows past one line of height.
       */}
      <span className="flex min-w-0 items-center gap-[var(--space-2)] text-[length:var(--font-size-base)]">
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
          <Avatar
            userId={task.assignee.id}
            name={assigneeDisplayName ?? task.assignee.userName}
            avatarUrl={assigneeRoster?.avatarUrl ?? null}
            size={20}
            className="shrink-0"
          />
        )}
        {assignmentLocked ? (
          <span className="min-w-0 flex-1 truncate" title={assigneeDisplayName ?? 'Unassigned'}>
            {assigneeDisplayName ?? 'Unassigned'}
          </span>
        ) : (
          <button
            type="button"
            className={clsx(linkButtonClass, 'min-w-0 flex-1 truncate text-left')}
            disabled={isAssigneePending}
            onClick={onOpenAssigneePicker}
            title={assigneeDisplayName ?? 'Unassigned'}
          >
            {assigneeDisplayName ?? 'Unassigned'}
          </button>
        )}
        {assignmentLocked && (
          <span
            role="img"
            aria-label={`Locked while ${STATUS_LABELS[task.status]}`}
            title={`Locked while ${STATUS_LABELS[task.status]}`}
            className="inline-flex shrink-0 text-text-muted"
          >
            <LockIcon />
          </span>
        )}
        {isAssigneePending && (
          <span role="status" className={clsx(pendingClass, 'shrink-0')}>
            Saving…
          </span>
        )}
      </PropertyRow>

      <PropertyRow label="Reviewer">
        {/*
         * R3 (2026-11-26, SPEC §12.1): reuses the board card's avatar-ring
         * indicator instead of a filled text chip — one line, state carried
         * by ring style + badge shape + the status word, never colour alone
         * (`frontend.md` §8). `—` outside Review keeps the previous, pre-A1
         * reading for a task that was never sent for review.
         */}
        {task.status === 'Review' ? (
          <>
            <ReviewerAvatar
              reviewer={
                task.reviewer === null
                  ? null
                  : {
                      id: task.reviewer.id,
                      name: reviewerDisplayName ?? task.reviewer.userName,
                      avatarUrl: reviewerRoster?.avatarUrl ?? null,
                      isDeactivated: reviewerDeactivated === true,
                    }
              }
              isCompleted={task.reviewCompletedAt !== null}
              size={20}
            />
            {task.reviewer !== null ? (
              <span className="min-w-0 flex-1 truncate" title={reviewerDisplayName ?? task.reviewer.userName}>
                {reviewerDisplayName}
                {reviewerDeactivated && <span className="text-text-muted"> (deactivated)</span>}
              </span>
            ) : (
              <span className="min-w-0 flex-1 truncate text-[length:var(--font-size-xs)] font-medium text-warning">
                Needs a reviewer
              </span>
            )}
            {task.reviewer !== null && (
              <span
                className={clsx(
                  'shrink-0 text-[length:var(--font-size-xs)] font-medium',
                  task.reviewCompletedAt !== null ? 'text-success' : 'text-warning',
                )}
              >
                {task.reviewCompletedAt !== null ? 'reviewed' : 'in review'}
              </span>
            )}
          </>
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
