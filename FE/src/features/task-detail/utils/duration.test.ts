import { describe, expect, it } from 'vitest'

import { describeDurationError, formatDuration, formatWorkedOn, parseDurationInput } from './duration'

const limits = { minMinutesPerEntry: 1, maxMinutesPerEntry: 960 }

function minutesOf(text: string) {
  const result = parseDurationInput(text, limits)
  return result.ok ? result.minutes : result.code
}

describe('parseDurationInput (f11 R8a, AC33)', () => {
  it.each([
    ['1.5', 90],
    ['1.5h', 90],
    ['1,5', 90],
    ['.5', 30],
    ['0.25', 15],
    ['2', 120],
    ['2h', 120],
    ['2 h', 120],
    ['1h30', 90],
    ['1h30m', 90],
    ['1h 30m', 90],
    ['1H30', 90],
    ['1 h 5', 65],
    ['90m', 90],
    ['45 M', 45],
    ['  45m  ', 45],
    ['960m', 960],
    ['16', 960],
    ['16h', 960],
    ['15h59', 959],
    ['0.01', 1],
    ['1.33', 80],
    ['1.34', 80],
    ['1.01', 61],
    ['1m', 1],
  ])('%s -> %i minutes', (text, expected) => {
    expect(minutesOf(text)).toBe(expected)
  })

  it('rounds decimal hours half up to whole minutes', () => {
    // 0.0083.. never reachable with two decimals; .75h = 45, 1.25 = 75, 0.99 = 59.4 -> 59, 0.09 = 5.4 -> 5, 0.08 = 4.8 -> 5
    expect(minutesOf('0.99')).toBe(59)
    expect(minutesOf('0.09')).toBe(5)
    expect(minutesOf('0.08')).toBe(5)
    expect(minutesOf('1.25')).toBe(75)
  })

  it('reports Required for empty or blank input', () => {
    expect(minutesOf('')).toBe('Client.TimeEntry.Duration.Required')
    expect(minutesOf('   ')).toBe('Client.TimeEntry.Duration.Required')
  })

  it.each(['abc', 'h', '.', '-1', '-1h', '1.5m', '1.555', '1h30h', '1h60', '1h 75m', '1d', '1..5', '1h30mm', 'one hour', '12345h', '99999m', '1:30'])(
    '%s is Unparseable',
    (text) => {
      expect(minutesOf(text)).toBe('Client.TimeEntry.Duration.Unparseable')
    },
  )

  it('treats input longer than 16 characters as Unparseable, even if its trimmed prefix would parse', () => {
    expect(minutesOf('1'.padEnd(17, ' ') + 'h')).toBe('Client.TimeEntry.Duration.Unparseable')
    expect(minutesOf('1.5h'.padStart(17, '0'))).toBe('Client.TimeEntry.Duration.Unparseable')
  })

  it.each(['0', '0m', '0.0', '0h', '16h1', '961m', '16.5', '0h0', '0h0m', '1000m'])('%s is OutOfRange', (text) => {
    expect(minutesOf(text)).toBe('Client.TimeEntry.Duration.OutOfRange')
  })

  it.each(['17', '20', '90', '100', '999'])('bare whole number %s is BareHoursTooLarge', (text) => {
    expect(minutesOf(text)).toBe('Client.TimeEntry.Duration.BareHoursTooLarge')
  })

  it('range comes from the limits it is given', () => {
    expect(parseDurationInput('30m', { minMinutesPerEntry: 5, maxMinutesPerEntry: 20 })).toEqual({
      ok: false,
      code: 'Client.TimeEntry.Duration.OutOfRange',
    })
    expect(parseDurationInput('4m', { minMinutesPerEntry: 5, maxMinutesPerEntry: 20 })).toEqual({
      ok: false,
      code: 'Client.TimeEntry.Duration.OutOfRange',
    })
  })

  it('round-trips every n in 1..960 through formatDuration', () => {
    for (let n = 1; n <= 960; n += 1) {
      expect(parseDurationInput(formatDuration(n), limits)).toEqual({ ok: true, minutes: n })
    }
  })
})

describe('formatDuration', () => {
  it.each([
    [0, '0m'],
    [1, '1m'],
    [45, '45m'],
    [60, '1h'],
    [90, '1h 30m'],
    [120, '2h'],
    [165, '2h 45m'],
    [960, '16h'],
  ])('%i -> %s', (minutes, expected) => {
    expect(formatDuration(minutes)).toBe(expected)
  })
})

describe('describeDurationError (SPEC §12.1 copy)', () => {
  it('fills the limits and the typed number', () => {
    expect(describeDurationError('Client.TimeEntry.Duration.Required', limits, '')).toBe('Enter the time spent.')
    expect(describeDurationError('Client.TimeEntry.Duration.Unparseable', limits, 'x')).toBe('Enter time like 1.5, 1h30 or 90m.')
    expect(describeDurationError('Client.TimeEntry.Duration.OutOfRange', limits, '0')).toBe('Enter between 1m and 16h.')
    expect(describeDurationError('Client.TimeEntry.Duration.BareHoursTooLarge', limits, ' 20 ')).toBe(
      '20 hours is over the 16h limit. For minutes, type 20m.',
    )
  })
})

describe('formatWorkedOn', () => {
  it('formats a date without timezone shifting', () => {
    expect(formatWorkedOn('2026-11-20')).toBe('20 Nov')
    expect(formatWorkedOn('2026-01-05')).toBe('5 Jan')
  })
})
