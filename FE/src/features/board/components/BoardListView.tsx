import clsx from 'clsx'
import { Link } from 'react-router-dom'

import { describeError } from '../../../api/errorMessages'
import type { BoardSort, TaskSummary } from '../../../api/types'
import { Avatar } from '../../../shared/components/Avatar'
import { Button } from '../../../shared/components/Button'
import { DueChip, OverdueChip } from '../../../shared/components/DueDateChips'
import { PriorityIcon } from '../../../shared/components/PriorityIcon'
import { useUsersQuery } from '../../../shared/hooks/useUsersQuery'
import { STATUS_LABELS } from '../../../shared/lib/statusLabels'
import { userLabel } from '../../../shared/lib/userLabel'
import { useProjectTaskListQuery } from '../hooks/useProjectTaskListQuery'

const cellClass = 'px-[var(--space-3)] py-[var(--space-2)] text-left align-middle'

/** Which sort each header sets, and the direction the server gives it. Status and Assignee have no server sort, so they stay plain text. */
const SORTABLE_HEADERS: Record<string, { sort: BoardSort; direction: 'ascending' | 'descending'; hint: string }> = {
  Task: { sort: 'newest', direction: 'descending', hint: 'Sort by newest first' },
  Priority: { sort: 'priority', direction: 'ascending', hint: 'Sort by priority: Urgent first' },
  Due: { sort: 'dueDate', direction: 'ascending', hint: 'Sort by due date: earliest first, undated last' },
}

function ArrowIcon({ direction }: { direction: 'ascending' | 'descending' }) {
  return (
    <svg aria-hidden="true" width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.4" strokeLinecap="round" strokeLinejoin="round" data-direction={direction}>
      {direction === 'ascending' ? <path d="M12 19V5m-6 6 6-6 6 6" /> : <path d="M12 5v14m-6-6 6 6 6-6" />}
    </svg>
  )
}

interface HeaderProps {
  label: string
  width: string
  sort: BoardSort
  onSortChange: (sort: BoardSort) => void
}

function Header({ label, width, sort, onSortChange }: HeaderProps) {
  const sortable = SORTABLE_HEADERS[label]

  if (sortable === undefined) {
    return (
      <th scope="col" className={clsx(cellClass, width)}>
        {label}
      </th>
    )
  }

  const active = sortable.sort === sort

  return (
    <th scope="col" aria-sort={active ? sortable.direction : 'none'} className={clsx(cellClass, width, active && 'text-text')}>
      <button
        type="button"
        title={sortable.hint}
        className="inline-flex cursor-pointer items-center gap-[var(--space-1)] border-0 bg-transparent p-0 text-[length:inherit] [font:inherit] text-inherit hover:text-text"
        onClick={() => onSortChange(sortable.sort)}
      >
        {label}
        {active && <ArrowIcon direction={sortable.direction} />}
      </button>
    </th>
  )
}

interface BoardListViewProps {
  sort: BoardSort
  onSortChange: (sort: BoardSort) => void
}

/**
 * `docs/design/SPEC.md` section 14, the Board's List segment: one flat table of the project's
 * tasks in the order the server gives for `sort` (`GET projects/{id}/tasks`, no `status`,
 * so the order runs across every status), 50 rows a page with a "Show more" at the bottom.
 * The Sort menu and the Task / Priority / Due headers set the same `?sort=`; the headers
 * the server has no sort for (Status, Assignee) are plain text, never a client-side re-sort
 * of a partial page.
 */
export function BoardListView({ sort, onSortChange }: BoardListViewProps) {
  const usersQuery = useUsersQuery()
  const listQuery = useProjectTaskListQuery(sort)

  if (listQuery.isPending) {
    return (
      <p role="status" className="mt-[var(--space-5)] text-[length:var(--font-size-sm)] text-text-muted">
        Loading…
      </p>
    )
  }

  if (listQuery.isError) {
    return (
      <div
        role="alert"
        className="m-[var(--space-4)] flex flex-col items-start gap-[var(--space-3)] rounded-md border border-danger-border bg-danger-surface p-[var(--space-4)] text-danger"
      >
        <p>{describeError(listQuery.error)}</p>
        <Button type="button" onClick={() => listQuery.refetch()}>
          Try again
        </Button>
      </div>
    )
  }

  const seen = new Set<number>()
  const items: TaskSummary[] = []
  for (const page of listQuery.data.pages) {
    for (const task of page.result ?? []) {
      // A page boundary can repeat a row if data changed between two reads; keep the first.
      if (!seen.has(task.id)) {
        seen.add(task.id)
        items.push(task)
      }
    }
  }

  const totalItems = listQuery.data.pages.at(-1)?.pagination?.totalItems ?? items.length

  if (items.length === 0) {
    return <p className="mt-[var(--space-5)] text-[length:var(--font-size-sm)] text-text-muted">No tasks yet.</p>
  }

  return (
    // `%` column widths and wrapping cell content; below 640px the table keeps a 640px floor inside its own scroll area, because the due and overdue chips cannot fit a 390px table without overlapping the next column.
    <div className="bg-surface">
      <table className="w-full table-fixed border-collapse text-[length:var(--font-size-sm)] max-[640px]:min-w-[640px]">
        <thead className="sticky top-0 z-[1] bg-surface">
          <tr className="text-left text-text-muted">
            <Header label="Task" width="w-[34%]" sort={sort} onSortChange={onSortChange} />
            <Header label="Status" width="w-[15%]" sort={sort} onSortChange={onSortChange} />
            <Header label="Priority" width="w-[15%]" sort={sort} onSortChange={onSortChange} />
            <Header label="Due" width="w-[17%]" sort={sort} onSortChange={onSortChange} />
            <Header label="Assignee" width="w-[19%]" sort={sort} onSortChange={onSortChange} />
          </tr>
        </thead>
        <tbody>
          {items.map((task) => {
            const person = task.assignee === null ? null : (usersQuery.data?.find((user) => user.id === task.assignee!.id) ?? task.assignee)

            return (
              <tr key={task.id} className="border-t border-border">
                <td className={cellClass}>
                  <Link to={`/tasks/${task.id}`} className="flex min-w-0 items-baseline gap-[var(--space-2)] text-text no-underline hover:underline">
                    <span className="shrink-0 font-mono text-[length:var(--font-size-xs)] text-text-muted">#{task.id}</span>
                    <span className="min-w-0 break-words font-medium">{task.title}</span>
                  </Link>
                </td>
                <td className={cellClass}>
                  <span className="inline-flex max-w-full items-center rounded-pill border border-border bg-surface-raised px-[8px] text-[length:var(--font-size-xs)] leading-5 whitespace-nowrap text-text-muted">
                    <span className="truncate">{STATUS_LABELS[task.status]}</span>
                  </span>
                </td>
                <td className={cellClass}>
                  <span className="inline-flex items-center gap-[var(--space-1)]">
                    <PriorityIcon priority={task.priority} />
                    {task.priority}
                  </span>
                </td>
                <td className={cellClass}>{task.isOverdue ? <OverdueChip dueDate={task.dueDate} /> : <DueChip dueDate={task.dueDate} />}</td>
                <td className={cellClass}>
                  {person !== null ? (
                    <span className="inline-flex items-center gap-[var(--space-2)]">
                      <Avatar
                        userId={task.assignee!.id}
                        name={userLabel(person)}
                        avatarUrl={usersQuery.data?.find((user) => user.id === task.assignee!.id)?.avatarUrl ?? null}
                        size={20}
                      />
                      {userLabel(person)}
                    </span>
                  ) : (
                    <span className="text-text-muted">Unassigned</span>
                  )}
                </td>
              </tr>
            )
          })}
          {listQuery.hasNextPage && (
            <tr className="border-t border-border">
              <td className={cellClass} colSpan={5}>
                <Button type="button" size="sm" loading={listQuery.isFetchingNextPage} onClick={() => void listQuery.fetchNextPage()}>
                  {listQuery.isFetchingNextPage ? 'Loading…' : `Show more (${items.length} of ${totalItems})`}
                </Button>
              </td>
            </tr>
          )}
        </tbody>
      </table>
    </div>
  )
}
