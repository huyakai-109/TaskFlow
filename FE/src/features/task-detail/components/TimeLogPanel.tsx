import { useState } from 'react'

import { ApiError } from '../../../api/client'
import { describeError, describeErrorCode } from '../../../api/errorMessages'
import type { TimeEntry, TimeEntryUser } from '../../../api/types'
import { Avatar } from '../../../shared/components/Avatar'
import { Button } from '../../../shared/components/Button'
import { OverflowMenu } from '../../../shared/components/OverflowMenu'
import { useUsersQuery } from '../../../shared/hooks/useUsersQuery'
import { userLabel } from '../../../shared/lib/userLabel'
import { useCreateTimeEntryMutation } from '../hooks/useCreateTimeEntryMutation'
import { useDeleteTimeEntryMutation } from '../hooks/useDeleteTimeEntryMutation'
import { useTimeEntriesQuery } from '../hooks/useTimeEntriesQuery'
import { useTimeSummaryQuery } from '../hooks/useTimeSummaryQuery'
import { useUpdateTimeEntryMutation } from '../hooks/useUpdateTimeEntryMutation'
import { formatDuration, formatWorkedOn } from '../utils/duration'

import { DeleteTimeEntryDialog } from './DeleteTimeEntryDialog'
import { KindChip } from './KindChip'
import { TimeEntryDialog } from './TimeEntryDialog'

interface TimeLogPanelProps {
  taskId: number
  /** `TaskDetail.createdAt`; its date is the lower bound hint of the date picker. */
  taskCreatedAt: string
  /** Success and refusal notices go through the page's `MoveToast` live region. */
  onNotify: (message: string) => void
}

const noteClass = 'text-[length:var(--font-size-sm)] text-text-muted'
type DialogState = { kind: 'log' } | { kind: 'edit'; entry: TimeEntry } | { kind: 'delete'; entry: TimeEntry } | null

/**
 * Time log (SPEC §12.1, f11 R8-R13): totals, a collapsible per-person split,
 * the paged entry list, and the Log time / Edit / Delete dialogs. Which
 * actions appear is decided by the server flags (`canLogWork`, `canLogReview`,
 * `canEdit`, `canDelete`); nothing here re-derives them.
 */
export function TimeLogPanel({ taskId, taskCreatedAt, onNotify }: TimeLogPanelProps) {
  const summaryQuery = useTimeSummaryQuery(taskId)
  const entriesQuery = useTimeEntriesQuery(taskId)
  const usersQuery = useUsersQuery()
  const createMutation = useCreateTimeEntryMutation(taskId)
  const updateMutation = useUpdateTimeEntryMutation(taskId)
  const deleteMutation = useDeleteTimeEntryMutation(taskId)
  const [dialog, setDialog] = useState<DialogState>(null)

  const entries = entriesQuery.data?.pages.flatMap((page) => page.result ?? []) ?? []
  const summary = summaryQuery.data
  const canLog = summary !== undefined && (summary.canLogWork || summary.canLogReview)

  function person(user: TimeEntryUser) {
    const roster = usersQuery.data?.find((candidate) => candidate.id === user.id) ?? null
    const name = userLabel(roster ?? user)
    return { name, avatarUrl: roster?.avatarUrl ?? null, deactivated: !user.isActive }
  }

  function closeDialog() {
    createMutation.reset()
    updateMutation.reset()
    deleteMutation.reset()
    setDialog(null)
  }

  // The edit dialog's retry uses the freshest `version` the refetch brought in.
  function liveEntry(entry: TimeEntry): TimeEntry {
    return entries.find((candidate) => candidate.id === entry.id) ?? entry
  }

  const deleteError = deleteMutation.error
  const deleteMessage =
    deleteError === null
      ? null
      : deleteError instanceof ApiError
        ? describeErrorCode(deleteError.errorCode)
        : describeError(deleteError)

  return (
    <section aria-labelledby="time-log-heading" className="rounded-card-lg border border-border bg-surface p-[var(--space-4)] shadow-card">
      <div className="flex items-start justify-between gap-3">
        <div className="min-w-0">
          <h2 id="time-log-heading" className="m-0 text-[length:var(--font-size-md)] leading-6 font-semibold">
            Time log
          </h2>
          {summary !== undefined && (
            <p className="m-0 mt-[2px] text-[length:var(--font-size-sm)] text-text-muted">
              <span className="whitespace-nowrap">
                Work <b className="font-semibold text-text">{formatDuration(summary.workMinutes)}</b>
              </span>{' '}
              ·{' '}
              <span className="whitespace-nowrap">
                Review <b className="font-semibold text-text">{formatDuration(summary.reviewMinutes)}</b>
              </span>{' '}
              ·{' '}
              <span className="whitespace-nowrap">
                Total <b className="font-semibold text-text">{formatDuration(summary.totalMinutes)}</b>
              </span>
            </p>
          )}
        </div>
        {canLog && (
          <Button type="button" size="sm" className="shrink-0 whitespace-nowrap" onClick={() => setDialog({ kind: 'log' })}>
            Log time
          </Button>
        )}
      </div>

      {summaryQuery.isPending && (
        <p role="status" className={`${noteClass} m-0 mt-3`}>
          Loading time log…
        </p>
      )}
      {summaryQuery.isError && (
        <p role="alert" className={`${noteClass} m-0 mt-3`}>
          {describeError(summaryQuery.error)}
        </p>
      )}

      {summary !== undefined && summary.byUser.length > 0 && (
        <details open className="group mt-3 border-t border-border/55 pt-2">
          <summary className="cursor-pointer list-none text-[length:var(--font-size-sm)] text-text-muted [&::-webkit-details-marker]:hidden">
            <span aria-hidden="true" className="group-open:hidden">▸ </span>
            <span aria-hidden="true" className="hidden group-open:inline">▾ </span>
            By person
          </summary>
          <ul className="m-0 list-none p-0">
            {summary.byUser.map((row) => {
              const { name, avatarUrl, deactivated } = person(row.user)

              return (
                <li
                  key={row.user.id}
                  className="grid min-h-8 grid-cols-[20px_minmax(0,1fr)_auto] items-center gap-2 text-[length:var(--font-size-sm)]"
                >
                  <Avatar userId={row.user.id} name={name} avatarUrl={avatarUrl} size={20} />
                  <span className="truncate" title={name}>
                    {name}
                    {deactivated && <span className="text-text-muted"> (deactivated)</span>}
                  </span>
                  <span className="text-right text-text-muted tabular-nums">
                    Work {formatDuration(row.workMinutes)} · Review {formatDuration(row.reviewMinutes)}
                  </span>
                </li>
              )
            })}
          </ul>
        </details>
      )}

      <div className="mt-3">
        {entriesQuery.isPending && (
          <p role="status" className={`${noteClass} m-0`}>
            Loading entries…
          </p>
        )}
        {entriesQuery.isError && (
          <p role="alert" className={`${noteClass} m-0`}>
            {describeError(entriesQuery.error)}
          </p>
        )}
        {entriesQuery.isSuccess && entries.length === 0 && (
          <div className="rounded-lg border border-dashed border-dashed-border p-5 text-center text-text-muted">No time logged yet.</div>
        )}
        {entries.length > 0 && (
          <ul className="m-0 list-none p-0">
            {entries.map((entry) => {
              const { name, avatarUrl, deactivated } = person(entry.user)
              const items = [
                ...(entry.canEdit ? [{ key: 'edit', label: 'Edit', onSelect: () => setDialog({ kind: 'edit', entry }) }] : []),
                ...(entry.canDelete
                  ? [{ key: 'delete', label: 'Delete', tone: 'danger' as const, onSelect: () => setDialog({ kind: 'delete', entry }) }]
                  : []),
              ]

              return (
                <li key={entry.id} className="grid grid-cols-[32px_minmax(0,1fr)_auto] items-start gap-x-3 border-t border-border/55 py-3 first:border-t-0">
                  <Avatar userId={entry.user.id} name={name} avatarUrl={avatarUrl} size={32} />
                  <div className="min-w-0">
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="max-w-full truncate font-semibold" title={name}>
                        {name}
                        {deactivated && <span className="font-normal text-text-muted"> (deactivated)</span>}
                      </span>
                      <KindChip kind={entry.kind} />
                      <span className="font-semibold">{formatDuration(entry.minutes)}</span>
                    </div>
                    <div className="mt-1 text-[length:var(--font-size-xs)] leading-4 text-text-muted">
                      {formatWorkedOn(entry.workedOn)}
                      {entry.note !== null && entry.note !== '' && (
                        <p className="m-0 mt-1 line-clamp-2 text-[length:var(--font-size-sm)] leading-[18px] break-words text-text/85">
                          {entry.note}
                        </p>
                      )}
                    </div>
                  </div>
                  <OverflowMenu items={items} label={`More actions for ${name}'s ${formatDuration(entry.minutes)} entry`} />
                </li>
              )
            })}
          </ul>
        )}
        {entriesQuery.hasNextPage && (
          <div className="mt-2 flex justify-center">
            <Button type="button" size="sm" loading={entriesQuery.isFetchingNextPage} onClick={() => void entriesQuery.fetchNextPage()}>
              Show more
            </Button>
          </div>
        )}
      </div>

      {dialog?.kind === 'log' && summary !== undefined && (
        <TimeEntryDialog
          mode="create"
          summary={summary}
          taskCreatedDate={taskCreatedAt.slice(0, 10)}
          isPending={createMutation.isPending}
          error={createMutation.error}
          onCancel={closeDialog}
          onSubmit={(values) =>
            createMutation.mutate(values, {
              onSuccess: () => {
                closeDialog()
                onNotify('Time logged.')
              },
            })
          }
        />
      )}

      {dialog?.kind === 'edit' && summary !== undefined && (
        <TimeEntryDialog
          mode="edit"
          summary={summary}
          taskCreatedDate={taskCreatedAt.slice(0, 10)}
          entry={dialog.entry}
          isPending={updateMutation.isPending}
          error={updateMutation.error}
          onCancel={closeDialog}
          onSubmit={(values) =>
            updateMutation.mutate(
              {
                entryId: dialog.entry.id,
                minutes: values.minutes,
                workedOn: values.workedOn,
                note: values.note,
                version: liveEntry(dialog.entry).version,
              },
              {
                onSuccess: () => {
                  closeDialog()
                  onNotify('Entry updated.')
                },
              },
            )
          }
        />
      )}

      {dialog?.kind === 'delete' && (
        <DeleteTimeEntryDialog
          isPending={deleteMutation.isPending}
          errorMessage={deleteMessage}
          onCancel={closeDialog}
          onConfirm={() =>
            deleteMutation.mutate(
              { entryId: dialog.entry.id, version: liveEntry(dialog.entry).version },
              {
                onSuccess: () => {
                  closeDialog()
                  onNotify('Entry deleted.')
                },
              },
            )
          }
        />
      )}
    </section>
  )
}
