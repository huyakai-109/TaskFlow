import clsx from 'clsx'
import { useId, useRef, useState } from 'react'
import type { FormEvent } from 'react'

import { ApiError } from '../../../api/client'
import { describeErrorCode } from '../../../api/errorMessages'
import type { TimeEntry, TimeEntryKind, TimeSummary } from '../../../api/types'
import { Button } from '../../../shared/components/Button'
import { useDialogA11y } from '../../../shared/hooks/useDialogA11y'
import { describeDurationError, formatDuration, formatWorkedOn, parseDurationInput } from '../utils/duration'

import { KindChip } from './KindChip'

export interface TimeEntryValues {
  kind: TimeEntryKind
  minutes: number
  workedOn: string
  note: string | null
}

interface TimeEntryDialogProps {
  /** `create` = Log time; `edit` = Edit time entry (kind read-only, f11 R11). */
  mode: 'create' | 'edit'
  /** `canLogWork`/`canLogReview`, `today` and `limits` all come from the server; nothing here re-derives them. */
  summary: TimeSummary
  /** `yyyy-MM-dd` of the task's creation, the lower bound hint for the date picker (SPEC §12.1). */
  taskCreatedDate: string
  /** Edit only: the entry being changed. Read once for the starting values. */
  entry?: TimeEntry
  isPending: boolean
  /** The last failed request, if any. The dialog stays open and keeps every field as typed. */
  error: unknown
  onCancel: () => void
  onSubmit: (values: TimeEntryValues) => void
}

const KIND_REASONS: Record<TimeEntryKind, string> = {
  Work: 'Only people who held this task can log work',
  Review: 'Only someone who reviewed this task can log review time',
}

const DATE_CODES = new Set(['FutureDate', 'TooOld', 'BeforeTaskCreated', 'DailyLimitExceeded'])
const KIND_CODES = new Set(['StatusNotAllowed', 'NotHolder', 'NotReviewer'])

const fieldLabelClass = 'text-[length:var(--font-size-sm)] font-semibold'
const inputClass =
  'w-full rounded-control border bg-bg px-3 py-2 text-[length:var(--font-size-base)] text-text [font:inherit] disabled:opacity-60'
const helpClass = 'm-0 text-[length:var(--font-size-xs)] leading-4 text-text-muted'
const errorClass = 'm-0 text-[length:var(--font-size-xs)] leading-4 text-danger'

function subtractDays(isoDate: string, days: number): string {
  const [year, month, day] = isoDate.split('-').map(Number)
  const date = new Date(Date.UTC(year, month - 1, day - days))
  return date.toISOString().slice(0, 10)
}

/** `Request.Validation.Failed`'s message for one field, matched ignoring case (the wire key is a property name). */
function validationMessage(error: unknown, key: string): string | null {
  if (!(error instanceof ApiError) || error.errorCode !== 'Request.Validation.Failed') {
    return null
  }

  const match = error.validates?.find((item) => item.key.toLowerCase() === key)
  return match?.errors[0] ?? null
}

/**
 * Log time / Edit time entry (SPEC §12.1, f11 R8, R8a). One text input is
 * parsed by `parseDurationInput`; only the resulting integer minutes is sent.
 * Client duration errors show on blur or submit, never while typing. A server
 * refusal keeps the dialog open with the input intact and shows its copy
 * under the field it belongs to.
 */
export function TimeEntryDialog({ mode, summary, taskCreatedDate, entry, isPending, error, onCancel, onSubmit }: TimeEntryDialogProps) {
  const { limits } = summary
  const ids = useId()
  const durationRef = useRef<HTMLInputElement>(null)
  const [kind, setKind] = useState<TimeEntryKind>(entry?.kind ?? (summary.canLogWork ? 'Work' : 'Review'))
  const [durationText, setDurationText] = useState(entry === undefined ? '' : formatDuration(entry.minutes))
  const [workedOn, setWorkedOn] = useState(entry?.workedOn ?? summary.today)
  const [note, setNote] = useState(entry?.note ?? '')
  // `touched` needs a real interaction: a blur the user did not cause (focus moving on open, StrictMode's effect replay returning focus to the opener) must not count.
  const [durationDirty, setDurationDirty] = useState(false)
  const [durationTouched, setDurationTouched] = useState(false)
  const [submitted, setSubmitted] = useState(false)

  useDialogA11y(durationRef, onCancel, isPending)

  const parsed = parseDurationInput(durationText, limits)
  const showDurationError = !parsed.ok && (durationTouched || submitted)
  const durationError = parsed.ok ? null : describeDurationError(parsed.code, limits, durationText)
  const minDate = (() => {
    const backdate = subtractDays(summary.today, limits.maxBackdateDays)
    return taskCreatedDate > backdate ? taskCreatedDate : backdate
  })()

  const errorCode = error instanceof ApiError ? error.errorCode : null
  const codeSuffix = errorCode === null ? null : errorCode.split('.').pop()!
  const isTimeEntryError = errorCode !== null && errorCode.startsWith('TimeEntry.')
  const serverCopy =
    error === null || error === undefined ? null : describeErrorCode(errorCode, null, { date: formatWorkedOn(workedOn) })
  const serverMinutesError = validationMessage(error, 'minutes')
  const serverDateError = isTimeEntryError && codeSuffix !== null && DATE_CODES.has(codeSuffix) ? serverCopy : validationMessage(error, 'workedon')
  const serverKindError = isTimeEntryError && codeSuffix !== null && KIND_CODES.has(codeSuffix) ? serverCopy : null
  const serverFormError =
    serverCopy !== null && serverDateError === null && serverKindError === null && serverMinutesError === null ? serverCopy : null

  const kindEnabled: Record<TimeEntryKind, boolean> = { Work: summary.canLogWork, Review: summary.canLogReview }
  const disabledKinds = (['Work', 'Review'] as const).filter((candidate) => !kindEnabled[candidate])

  function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setSubmitted(true)

    if (!parsed.ok || isPending) {
      return
    }

    const trimmedNote = note.trim()
    onSubmit({ kind, minutes: parsed.minutes, workedOn, note: trimmedNote.length === 0 ? null : trimmedNote })
  }

  const title = mode === 'create' ? 'Log time' : 'Edit time entry'
  const submitLabel = mode === 'create' ? 'Log time' : 'Save'
  const durationDescribedBy = [
    showDurationError ? `${ids}-duration-error` : null,
    serverMinutesError !== null ? `${ids}-duration-server` : null,
    `${ids}-duration-logs`,
    `${ids}-duration-help`,
  ]
    .filter(Boolean)
    .join(' ')

  return (
    <div
      className="fixed inset-0 z-[100] flex items-center justify-center overflow-y-auto bg-overlay p-[var(--space-4)]"
      onClick={() => !isPending && onCancel()}
    >
      <form
        role="dialog"
        aria-modal="true"
        aria-labelledby={`${ids}-title`}
        noValidate
        className="my-auto flex w-full max-w-[440px] flex-col rounded-xl border border-border bg-surface-raised p-5 shadow-raised"
        onClick={(event) => event.stopPropagation()}
        onSubmit={handleSubmit}
      >
        <h2 id={`${ids}-title`} className="m-0 mb-4 text-[length:var(--font-size-dialog-title)] leading-6 font-semibold">
          {title}
        </h2>

        <div className="mb-[14px] flex flex-col gap-[6px]">
          <span id={`${ids}-kind-label`} className={fieldLabelClass}>
            Kind
          </span>
          {mode === 'edit' ? (
            <span className="flex">
              <KindChip kind={kind} />
            </span>
          ) : (
            <div
              role="radiogroup"
              aria-labelledby={`${ids}-kind-label`}
              aria-describedby={`${ids}-kind-reason`}
              className="grid grid-cols-2 gap-[3px] rounded-md border border-border bg-bg p-[3px]"
            >
              {(['Work', 'Review'] as const).map((option) => {
                const enabled = kindEnabled[option]
                const selected = kind === option

                return (
                  <button
                    key={option}
                    type="button"
                    role="radio"
                    aria-checked={selected}
                    disabled={!enabled || isPending}
                    className={clsx(
                      'min-h-9 cursor-pointer rounded-control border-0 px-[10px] py-[6px] text-center text-[length:var(--font-size-sm)] font-semibold disabled:cursor-not-allowed',
                      selected ? 'bg-accent-soft text-accent-ink' : 'bg-transparent text-text-muted',
                      !enabled && 'opacity-55',
                    )}
                    onClick={() => setKind(option)}
                  >
                    {option}
                  </button>
                )
              })}
            </div>
          )}
          <div id={`${ids}-kind-reason`} className="flex flex-col gap-1">
            {mode === 'create' &&
              disabledKinds.map((disabled) => (
                <p key={disabled} className="m-0 text-[length:var(--font-size-xs)] leading-4 text-warning">
                  {KIND_REASONS[disabled]}
                </p>
              ))}
            {serverKindError !== null && (
              <p role="alert" className={errorClass}>
                {serverKindError}
              </p>
            )}
          </div>
        </div>

        <div className="mb-[14px] flex flex-col gap-[6px]">
          <label htmlFor={`${ids}-duration`} className={fieldLabelClass}>
            Time spent
          </label>
          <input
            id={`${ids}-duration`}
            ref={durationRef}
            type="text"
            inputMode="text"
            autoComplete="off"
            maxLength={16}
            placeholder="e.g. 1.5, 1h30, 90m"
            value={durationText}
            disabled={isPending}
            aria-invalid={showDurationError || serverMinutesError !== null || undefined}
            aria-describedby={durationDescribedBy}
            className={clsx(inputClass, showDurationError || serverMinutesError !== null ? 'border-danger' : 'border-border')}
            onChange={(event) => {
              setDurationDirty(true)
              setDurationText(event.target.value)
            }}
            onBlur={() => {
              if (durationDirty) {
                setDurationTouched(true)
              }
            }}
          />
          <div id={`${ids}-duration-logs`} aria-live="polite" className="min-h-4 text-[length:var(--font-size-xs)] leading-4 text-success">
            {parsed.ok ? `Logs ${formatDuration(parsed.minutes)}` : ''}
          </div>
          {showDurationError && (
            <p id={`${ids}-duration-error`} className={errorClass}>
              {durationError}
            </p>
          )}
          {serverMinutesError !== null && (
            <p id={`${ids}-duration-server`} role="alert" className={errorClass}>
              {serverMinutesError}
            </p>
          )}
          <p id={`${ids}-duration-help`} className={helpClass}>
            Hours (1.5), hours and minutes (1h30) or minutes (90m).
          </p>
        </div>

        <div className="mb-[14px] flex flex-col gap-[6px]">
          <label htmlFor={`${ids}-date`} className={fieldLabelClass}>
            Date
          </label>
          <input
            id={`${ids}-date`}
            type="date"
            value={workedOn}
            min={minDate}
            max={summary.today}
            disabled={isPending}
            aria-invalid={serverDateError !== null || undefined}
            aria-describedby={serverDateError !== null ? `${ids}-date-error` : undefined}
            className={clsx(inputClass, serverDateError !== null ? 'border-danger' : 'border-border')}
            onChange={(event) => setWorkedOn(event.target.value)}
          />
          {serverDateError !== null && (
            <p id={`${ids}-date-error`} role="alert" className={errorClass}>
              {serverDateError}
            </p>
          )}
        </div>

        <div className="mb-[14px] flex flex-col gap-[6px]">
          <div className="flex items-baseline justify-between">
            <label htmlFor={`${ids}-note`} className={fieldLabelClass}>
              Note
            </label>
            <span className="text-[length:var(--font-size-xs)] text-text-muted">
              {note.length} / {limits.noteMaxLength}
            </span>
          </div>
          <textarea
            id={`${ids}-note`}
            rows={mode === 'edit' ? 2 : 3}
            maxLength={limits.noteMaxLength}
            placeholder="Optional"
            value={note}
            disabled={isPending}
            className={clsx(inputClass, 'resize-y border-border')}
            onChange={(event) => setNote(event.target.value)}
          />
        </div>

        {serverFormError !== null && (
          <p role="alert" className={clsx(errorClass, 'mb-[14px]')}>
            {serverFormError}
          </p>
        )}

        <div className="mt-1 flex justify-end gap-2">
          <Button type="button" onClick={onCancel} disabled={isPending}>
            Cancel
          </Button>
          <Button type="submit" variant="primary" loading={isPending} disabled={!parsed.ok}>
            {submitLabel}
          </Button>
        </div>
      </form>
    </div>
  )
}
