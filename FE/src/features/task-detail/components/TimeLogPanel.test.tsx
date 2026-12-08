import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { ApiError } from '../../../api/client'
import type { TimeEntry, TimeSummary } from '../../../api/types'

import { TimeLogPanel } from './TimeLogPanel'

const api = vi.hoisted(() => ({
  getTimeEntries: vi.fn(),
  getTimeSummary: vi.fn(),
  createTimeEntry: vi.fn(),
  updateTimeEntry: vi.fn(),
  deleteTimeEntry: vi.fn(),
}))

vi.mock('../../../api/timeEntries', () => api)
vi.mock('../../../shared/hooks/useUsersQuery', () => ({ useUsersQuery: () => ({ data: [] }) }))

const limits = { minMinutesPerEntry: 1, maxMinutesPerEntry: 960, maxMinutesPerDay: 960, maxBackdateDays: 30, editWindowDays: 7, noteMaxLength: 500 }
const lan = { id: 5, userName: 'lan', displayName: 'Lan', isActive: true }
const sam = { id: 6, userName: 'sam', displayName: null, isActive: false }

function entry(id: number, over: Partial<TimeEntry> = {}): TimeEntry {
  return { id, taskId: 1, kind: 'Work', minutes: 90, workedOn: '2026-11-24', note: null, user: lan, createdAt: '', updatedAt: '', version: `v${id}`, canEdit: false, canDelete: false, ...over }
}

function summary(over: Partial<TimeSummary> = {}): TimeSummary {
  return { taskId: 1, workMinutes: 90, reviewMinutes: 45, totalMinutes: 135, byUser: [{ user: lan, workMinutes: 90, reviewMinutes: 0 }, { user: sam, workMinutes: 0, reviewMinutes: 45 }], canLogWork: true, canLogReview: false, today: '2026-11-27', limits, ...over }
}

function page(rows: TimeEntry[], pageNumber = 1, totalPages = 1) {
  return { success: true, result: rows, pagination: { pageNumber, pageSize: 20, totalPages, totalItems: rows.length, currentCount: rows.length } }
}

const onNotify = vi.fn()
let client: QueryClient

function renderPanel() {
  client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={client}>
      <TimeLogPanel taskId={1} taskCreatedAt="2026-11-01T00:00:00Z" onNotify={onNotify} />
    </QueryClientProvider>,
  )
}

beforeEach(() => {
  api.getTimeSummary.mockResolvedValue(summary())
  api.getTimeEntries.mockResolvedValue(page([entry(1, { canEdit: true, canDelete: true, note: 'pairing' }), entry(2, { kind: 'Review', minutes: 45, user: sam })]))
})

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
})

describe('TimeLogPanel (f11 R8-R13, SPEC §12.1)', () => {
  it('renders totals, the by-person split with a deactivated suffix, and the entries', async () => {
    renderPanel()
    expect(await screen.findByText('Total')).toBeTruthy()
    expect(screen.getByText('2h 15m')).toBeTruthy()
    expect(screen.getByText('Work 1h 30m · Review 0m')).toBeTruthy()
    expect(screen.getByText('Work 0m · Review 45m')).toBeTruthy()
    expect((await screen.findAllByText(/\(deactivated\)/)).length).toBeGreaterThan(0)
    expect(await screen.findByText('pairing')).toBeTruthy()
  })

  it('prints zero totals as 0m and shows the empty state', async () => {
    api.getTimeSummary.mockResolvedValue(summary({ workMinutes: 0, reviewMinutes: 0, totalMinutes: 0, byUser: [] }))
    api.getTimeEntries.mockResolvedValue(page([]))
    renderPanel()
    expect(await screen.findByText('No time logged yet.')).toBeTruthy()
    expect(screen.getAllByText('0m')).toHaveLength(3)
    expect(screen.queryByText('By person')).toBeNull()
  })

  it('shows Log time only when the server flags allow logging', async () => {
    renderPanel()
    expect(await screen.findByRole('button', { name: 'Log time' })).toBeTruthy()
    cleanup()
    api.getTimeSummary.mockResolvedValue(summary({ canLogWork: false, canLogReview: false }))
    renderPanel()
    await screen.findByText('Total')
    expect(screen.queryByRole('button', { name: 'Log time' })).toBeNull()
  })

  it('offers the row menu only for entries the server flagged', async () => {
    renderPanel()
    await screen.findByText('pairing')
    expect(screen.getAllByRole('button', { name: /^More actions/ })).toHaveLength(1)
  })

  it('shows Edit and Delete according to canEdit and canDelete separately', async () => {
    api.getTimeEntries.mockResolvedValue(page([entry(1, { canEdit: false, canDelete: true })]))
    renderPanel()
    fireEvent.click(await screen.findByRole('button', { name: /^More actions/ }))
    expect(screen.queryByRole('menuitem', { name: 'Edit' })).toBeNull()
    expect(screen.getByRole('menuitem', { name: 'Delete' })).toBeTruthy()
  })

  it('confirms before deleting, then deletes with the entry version and refreshes the three queries', async () => {
    api.deleteTimeEntry.mockResolvedValue(undefined)
    renderPanel()
    const invalidate = vi.spyOn(client, 'invalidateQueries')
    fireEvent.click(await screen.findByRole('button', { name: /^More actions/ }))
    fireEvent.click(screen.getByRole('menuitem', { name: 'Delete' }))
    expect(screen.getByText('Delete this entry?')).toBeTruthy()
    expect(screen.getByText('It stays in the activity log.')).toBeTruthy()
    expect(api.deleteTimeEntry).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole('button', { name: 'Delete' }))
    await waitFor(() => expect(api.deleteTimeEntry).toHaveBeenCalledWith(1, 1, 'v1'))
    await waitFor(() => expect(onNotify).toHaveBeenCalledWith('Entry deleted.'))
    const keys = invalidate.mock.calls.map((call) => JSON.stringify(call[0]?.queryKey))
    expect(keys).toContain(JSON.stringify(['task', 1, 'time-entries']))
    expect(keys).toContain(JSON.stringify(['task', 1, 'time-summary']))
    expect(keys).toContain(JSON.stringify(['task', 1, 'history']))
  })

  it('cancelling the delete confirmation deletes nothing', async () => {
    renderPanel()
    fireEvent.click(await screen.findByRole('button', { name: /^More actions/ }))
    fireEvent.click(screen.getByRole('menuitem', { name: 'Delete' }))
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(api.deleteTimeEntry).not.toHaveBeenCalled()
    expect(screen.queryByText('Delete this entry?')).toBeNull()
  })

  it('keeps the delete dialog open with the mapped copy when the server refuses', async () => {
    api.deleteTimeEntry.mockRejectedValue(new ApiError(400, { success: false, errorCode: 'TimeEntry.Delete.EditWindowClosed' }, 'x'))
    renderPanel()
    fireEvent.click(await screen.findByRole('button', { name: /^More actions/ }))
    fireEvent.click(screen.getByRole('menuitem', { name: 'Delete' }))
    fireEvent.click(screen.getByRole('button', { name: 'Delete' }))
    expect(await screen.findByText('Entries can only be changed for 7 days.')).toBeTruthy()
    expect(screen.getByText('Delete this entry?')).toBeTruthy()
  })

  it('logs time: 1h30 sends minutes 90 and closes with a notice', async () => {
    api.createTimeEntry.mockResolvedValue(entry(3))
    renderPanel()
    fireEvent.click(await screen.findByRole('button', { name: 'Log time' }))
    const dialog = screen.getByRole('dialog')
    fireEvent.change(within(dialog).getByLabelText('Time spent'), { target: { value: '1h30' } })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Log time' }))
    await waitFor(() => expect(api.createTimeEntry).toHaveBeenCalledWith(1, { kind: 'Work', minutes: 90, workedOn: '2026-11-27', note: null }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(onNotify).toHaveBeenCalledWith('Time logged.')
  })

  it('keeps the dialog and the typed input when the server refuses a log', async () => {
    api.createTimeEntry.mockRejectedValue(new ApiError(400, { success: false, errorCode: 'TimeEntry.Create.DailyLimitExceeded' }, 'x'))
    renderPanel()
    fireEvent.click(await screen.findByRole('button', { name: 'Log time' }))
    const dialog = screen.getByRole('dialog')
    const input = within(dialog).getByLabelText('Time spent') as HTMLInputElement
    fireEvent.change(input, { target: { value: '9h' } })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Log time' }))
    expect(await screen.findByText('That would take you over 16 hours on 27 Nov.')).toBeTruthy()
    expect(input.value).toBe('9h')
  })

  it('edits with the entry version and without sending kind', async () => {
    api.updateTimeEntry.mockResolvedValue(entry(1))
    renderPanel()
    fireEvent.click(await screen.findByRole('button', { name: /^More actions/ }))
    fireEvent.click(screen.getByRole('menuitem', { name: 'Edit' }))
    const dialog = screen.getByRole('dialog')
    expect((within(dialog).getByLabelText('Time spent') as HTMLInputElement).value).toBe('1h 30m')
    fireEvent.change(within(dialog).getByLabelText('Time spent'), { target: { value: '2' } })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() =>
      expect(api.updateTimeEntry).toHaveBeenCalledWith(1, 1, { minutes: 120, workedOn: '2026-11-24', note: 'pairing', version: 'v1' }),
    )
  })

  it('loads the next page on Show more', async () => {
    api.getTimeEntries.mockResolvedValueOnce(page([entry(1)], 1, 2)).mockResolvedValueOnce(page([entry(2, { note: 'older' })], 2, 2))
    renderPanel()
    fireEvent.click(await screen.findByRole('button', { name: 'Show more' }))
    expect(await screen.findByText('older')).toBeTruthy()
    expect(api.getTimeEntries).toHaveBeenLastCalledWith(1, 2, 20, expect.anything())
    expect(screen.queryByRole('button', { name: 'Show more' })).toBeNull()
  })

  it('shows mapped errors when the summary or entries fail to load', async () => {
    api.getTimeSummary.mockRejectedValue(new ApiError(500, { success: false, errorCode: 'TimeEntry.GetSummary.Exception' }, 'x'))
    api.getTimeEntries.mockRejectedValue(new ApiError(500, { success: false, errorCode: 'TimeEntry.GetList.Exception' }, 'x'))
    renderPanel()
    expect(await screen.findByText('The time totals could not be loaded. Try again in a moment.')).toBeTruthy()
    expect(await screen.findByText('Time entries could not be loaded. Try again in a moment.')).toBeTruthy()
  })

  it('shows loading text first, with a labelled section and a labelled row menu', async () => {
    renderPanel()
    expect(screen.getByText('Loading time log…')).toBeTruthy()
    expect(screen.getByRole('region', { name: 'Time log' })).toBeTruthy()
    const menu = await screen.findByRole('button', { name: /^More actions for Lan's 1h 30m entry$/ })
    expect(menu.getAttribute('aria-haspopup')).toBe('menu')
  })
})
