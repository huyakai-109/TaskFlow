/** The four client-local duration errors (f11 R8a). The server never sends them, so they are not in `api/errorMessages.ts`. */
export type DurationErrorCode =
  | 'Client.TimeEntry.Duration.Required'
  | 'Client.TimeEntry.Duration.Unparseable'
  | 'Client.TimeEntry.Duration.OutOfRange'
  | 'Client.TimeEntry.Duration.BareHoursTooLarge'

export type DurationParseResult = { ok: true; minutes: number } | { ok: false; code: DurationErrorCode }

export interface DurationLimits {
  minMinutesPerEntry: number
  maxMinutesPerEntry: number
}

const MAX_INPUT_LENGTH = 16

const HOURS_AND_MINUTES = /^(\d{1,3})\s*h\s*(\d{1,2})\s*m?$/
const MINUTES = /^(\d{1,4})\s*m$/
const DECIMAL_HOURS = /^(\d{1,3})?(?:\.(\d{1,2}))?\s*(h?)$/
const BARE_WHOLE_NUMBER = /^\d+$/

function fail(code: DurationErrorCode): DurationParseResult {
  return { ok: false, code }
}

/**
 * `parseDurationInput` — f11 R8a, line for line: trim/lower-case, `,` to `.`,
 * then the first pattern that matches the whole string wins (hours-and-minutes,
 * minutes, decimal hours), then the 1..960 range from the server's `limits`.
 * Client-only: the API only ever receives the integer this returns.
 */
export function parseDurationInput(text: string, limits: DurationLimits): DurationParseResult {
  const s = text.trim().toLowerCase().replaceAll(',', '.')

  if (s.length === 0) {
    return fail('Client.TimeEntry.Duration.Required')
  }

  if (s.length > MAX_INPUT_LENGTH) {
    return fail('Client.TimeEntry.Duration.Unparseable')
  }

  let minutes: number

  const hm = HOURS_AND_MINUTES.exec(s)
  const m = hm === null ? MINUTES.exec(s) : null
  const decimal = hm === null && m === null ? DECIMAL_HOURS.exec(s) : null

  if (hm !== null) {
    const rest = Number(hm[2])

    if (rest > 59) {
      return fail('Client.TimeEntry.Duration.Unparseable')
    }

    minutes = Number(hm[1]) * 60 + rest
  } else if (m !== null) {
    minutes = Number(m[1])
  } else if (decimal !== null && (decimal[1] !== undefined || decimal[2] !== undefined)) {
    const whole = decimal[1] === undefined ? 0 : Number(decimal[1])
    const fraction = decimal[2] === undefined ? 0 : Number(decimal[2].padEnd(2, '0'))
    minutes = Math.round(((whole * 100 + fraction) * 60) / 100)
  } else {
    return fail('Client.TimeEntry.Duration.Unparseable')
  }

  if (minutes < limits.minMinutesPerEntry || minutes > limits.maxMinutesPerEntry) {
    return fail(minutes > limits.maxMinutesPerEntry && BARE_WHOLE_NUMBER.test(s) ? 'Client.TimeEntry.Duration.BareHoursTooLarge' : 'Client.TimeEntry.Duration.OutOfRange')
  }

  return { ok: true, minutes }
}

/** `{h}h {m}m`, omitting a zero part (`45m`, `2h`, `1h 30m`); 0 reads `0m`. */
export function formatDuration(minutes: number): string {
  const hours = Math.floor(minutes / 60)
  const rest = minutes % 60

  if (hours === 0) {
    return `${rest}m`
  }

  return rest === 0 ? `${hours}h` : `${hours}h ${rest}m`
}

/** SPEC §12.1 copy for the four client errors; `limits` fills `{min}`/max and `input` the `{n}` of `BareHoursTooLarge`. */
export function describeDurationError(code: DurationErrorCode, limits: DurationLimits, input: string): string {
  switch (code) {
    case 'Client.TimeEntry.Duration.Required':
      return 'Enter the time spent.'
    case 'Client.TimeEntry.Duration.Unparseable':
      return 'Enter time like 1.5, 1h30 or 90m.'
    case 'Client.TimeEntry.Duration.OutOfRange':
      return `Enter between ${formatDuration(limits.minMinutesPerEntry)} and ${formatDuration(limits.maxMinutesPerEntry)}.`
    case 'Client.TimeEntry.Duration.BareHoursTooLarge': {
      const n = input.trim()
      return `${n} hours is over the ${formatDuration(limits.maxMinutesPerEntry)} limit. For minutes, type ${n}m.`
    }
  }
}

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec']

/** `2026-11-20` -> `20 Nov` (SPEC §12.1 row date). Parsed by hand: `new Date('2026-11-20')` is UTC and would shift a day in some zones. */
export function formatWorkedOn(isoDate: string): string {
  const [, month, day] = isoDate.split('-')
  const index = Number(month) - 1

  if (!(index >= 0 && index < 12) || day === undefined) {
    return isoDate
  }

  return `${Number(day)} ${MONTHS[index]}`
}
