import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { ApiError } from '../../../api/client'
import { describeErrorCode } from '../../../api/errorMessages'
import type { TimeEntry, TimeSummary } from '../../../api/types'

import { TimeEntryDialog } from './TimeEntryDialog'

afterEach(cleanup)

const limits = { minMinutesPerEntry: 1, maxMinutesPerEntry: 960, maxMinutesPerDay: 960, maxBackdateDays: 30, editWindowDays: 7, noteMaxLength: 500 }

function summary(over: Partial<TimeSummary> = {}): TimeSummary {
  return { taskId: 1, workMinutes: 0, reviewMinutes: 0, totalMinutes: 0, byUser: [], canLogWork: true, canLogReview: false, today: '2026-11-27', limits, ...over }
}

const entry: TimeEntry = {
  id: 9, taskId: 1, kind: 'Review', minutes: 90, workedOn: '2026-11-26', note: 'looked at it',
  user: { id: 5, userName: 'm1', displayName: null, isActive: true },
  createdAt: '', updatedAt: '', version: 'v9', canEdit: true, canDelete: true,
}

function renderDialog(props: Partial<Parameters<typeof TimeEntryDialog>[0]> = {}) {
  const onSubmit = vi.fn()
  render(
    <TimeEntryDialog mode="create" summary={summary()} taskCreatedDate="2026-11-01" isPending={false} error={null} onCancel={() => {}} onSubmit={onSubmit} {...props} />,
  )
  return { onSubmit, input: screen.getByLabelText('Time spent') as HTMLInputElement }
}

const submitButton = () => screen.getByRole('button', { name: /^(Log time|Save)$/ }) as HTMLButtonElement

describe('TimeEntryDialog (f11 R8, R8a)', () => {
  it('enables only the kinds the server allows and says why the other is off', () => {
    renderDialog()
    expect((screen.getByRole('radio', { name: 'Work' }) as HTMLButtonElement).disabled).toBe(false)
    expect((screen.getByRole('radio', { name: 'Review' }) as HTMLButtonElement).disabled).toBe(true)
    expect(screen.getByText('Only someone who reviewed this task can log review time')).toBeTruthy()
    expect(screen.queryByText('Only people who held this task can log work')).toBeNull()
  })

  it('shows the work reason when only review is allowed, and starts on Review', () => {
    renderDialog({ summary: summary({ canLogWork: false, canLogReview: true }) })
    expect(screen.getByText('Only people who held this task can log work')).toBeTruthy()
    expect(screen.getByRole('radio', { name: 'Review' }).getAttribute('aria-checked')).toBe('true')
  })

  it('confirms the parsed duration in a polite live region, as you type', () => {
    const { input } = renderDialog()
    fireEvent.change(input, { target: { value: '1.5' } })
    const live = screen.getByText('Logs 1h 30m')
    expect(live.getAttribute('aria-live')).toBe('polite')
  })

  it('blocks submit until the input parses and sends only integer minutes', () => {
    const { input, onSubmit } = renderDialog()
    expect(submitButton().disabled).toBe(true)
    fireEvent.change(input, { target: { value: 'soon' } })
    expect(submitButton().disabled).toBe(true)
    fireEvent.change(input, { target: { value: '1h30' } })
    expect(submitButton().disabled).toBe(false)
    fireEvent.change(screen.getByLabelText('Note'), { target: { value: '  pairing  ' } })
    fireEvent.click(submitButton())
    expect(onSubmit).toHaveBeenCalledWith({ kind: 'Work', minutes: 90, workedOn: '2026-11-27', note: 'pairing' })
  })

  it('does not show client errors while typing, only after blur', () => {
    const { input } = renderDialog()
    fireEvent.change(input, { target: { value: '20' } })
    expect(screen.queryByText(/over the 16h limit/)).toBeNull()
    fireEvent.blur(input)
    expect(screen.getByText('20 hours is over the 16h limit. For minutes, type 20m.')).toBeTruthy()
    expect(input.getAttribute('aria-invalid')).toBe('true')
  })

  it.each([
    ['', 'Enter the time spent.'],
    ['x', 'Enter time like 1.5, 1h30 or 90m.'],
    ['0m', 'Enter between 1m and 16h.'],
    ['17', '17 hours is over the 16h limit. For minutes, type 17m.'],
  ])('renders the copy for %j on blur', (text, copy) => {
    const { input } = renderDialog()
    fireEvent.change(input, { target: { value: text } })
    fireEvent.blur(input)
    expect(screen.getByText(copy)).toBeTruthy()
  })

  it('shows the error on submit even if the field was never blurred', () => {
    renderDialog()
    fireEvent.submit(screen.getByRole('dialog'))
    expect(screen.getByText('Enter the time spent.')).toBeTruthy()
  })

  it('keeps the user input after a server failure and shows the date copy under the date', () => {
    const error = new ApiError(400, { success: false, errorCode: 'TimeEntry.Create.DailyLimitExceeded' }, 'x')
    const { input } = renderDialog({ error })
    fireEvent.change(input, { target: { value: '2h' } })
    expect(input.value).toBe('2h')
    expect(screen.getByText('That would take you over 16 hours on 27 Nov.')).toBeTruthy()
    expect(screen.getByLabelText('Date').getAttribute('aria-invalid')).toBe('true')
  })

  it('shows a server validation message on the minutes field', () => {
    const error = new ApiError(400, { success: false, errorCode: 'Request.Validation.Failed', validates: [{ key: 'Minutes', errors: ['Minutes must be between 1 and 960.'] }] }, 'x')
    renderDialog({ error })
    expect(screen.getByText('Minutes must be between 1 and 960.')).toBeTruthy()
  })

  it('shows a non-field refusal as one alert', () => {
    const error = new ApiError(400, { success: false, errorCode: 'TimeEntry.Create.Conflict' }, 'x')
    renderDialog({ error })
    expect(screen.getByRole('alert').textContent).toBe('Someone changed this meanwhile — refreshed, try again.')
  })

  it('shows a kind refusal under the kind control', () => {
    const error = new ApiError(400, { success: false, errorCode: 'TimeEntry.Create.NotHolder' }, 'x')
    renderDialog({ error })
    expect(screen.getByText('Only people who have held this task can log work on it.')).toBeTruthy()
  })

  it('edit mode pre-fills 1h 30m, shows the kind as a read-only chip, and has Save', () => {
    const { input, onSubmit } = renderDialog({ mode: 'edit', entry })
    expect(input.value).toBe('1h 30m')
    expect(screen.queryByRole('radio')).toBeNull()
    expect(screen.getByText('Review')).toBeTruthy()
    expect((screen.getByLabelText('Date') as HTMLInputElement).value).toBe('2026-11-26')
    fireEvent.click(screen.getByRole('button', { name: 'Save' }))
    expect(onSubmit).toHaveBeenCalledWith({ kind: 'Review', minutes: 90, workedOn: '2026-11-26', note: 'looked at it' })
  })

  it('limits the date picker from the server today, backdate limit and creation date', () => {
    renderDialog()
    const date = screen.getByLabelText('Date')
    expect(date.getAttribute('max')).toBe('2026-11-27')
    expect(date.getAttribute('min')).toBe('2026-11-01')
  })

  it('labels the note counter and caps it at the server limit', () => {
    renderDialog()
    const note = screen.getByLabelText('Note') as HTMLTextAreaElement
    expect(note.maxLength).toBe(500)
    fireEvent.change(note, { target: { value: 'abc' } })
    expect(screen.getByText('3 / 500')).toBeTruthy()
  })

  it('has every server code its own copy, none generic', () => {
    const codes = [
      'GetList.TaskNotFound', 'GetSummary.TaskNotFound',
      'Create.StatusNotAllowed', 'Create.NotHolder', 'Create.NotReviewer', 'Create.FutureDate', 'Create.TooOld',
      'Create.BeforeTaskCreated', 'Create.DailyLimitExceeded', 'Create.Conflict', 'Create.TaskNotFound',
      'Update.NotFound', 'Update.Conflict', 'Update.NotOwner', 'Update.EditWindowClosed', 'Update.FutureDate',
      'Update.TooOld', 'Update.BeforeTaskCreated', 'Update.DailyLimitExceeded',
      'Delete.NotFound', 'Delete.Conflict', 'Delete.NotOwner', 'Delete.EditWindowClosed',
      'GetList.Exception', 'GetSummary.Exception', 'Create.Exception', 'Update.Exception', 'Delete.Exception',
    ]
    for (const code of codes) {
      expect(describeErrorCode(`TimeEntry.${code}`), code).not.toBe('Something went wrong. Try again.')
      expect(describeErrorCode(`TimeEntry.${code}`, null, { date: '5 Nov' }), code).not.toMatch(/[{}]/)
    }
    expect(describeErrorCode('TimeEntry.Update.EditWindowClosed')).toBe('Entries can only be changed for 7 days.')
    expect(describeErrorCode('TimeEntry.Create.TooOld')).toBe('You can only log time for the last 30 days.')
    expect(describeErrorCode('TimeEntry.Create.BeforeTaskCreated')).toBe('That date is before this task was created.')
    expect(describeErrorCode('TimeEntry.Create.StatusNotAllowed')).toBe("Work can't be logged while the task is in Backlog.")
    expect(describeErrorCode('TimeEntry.Update.NotOwner')).toBe('You can only change your own entries.')
  })
})
