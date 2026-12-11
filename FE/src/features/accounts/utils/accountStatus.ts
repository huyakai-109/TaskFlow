import type { UserAdmin } from '../../../api/types'

export type AccountFilter = 'all' | 'locked' | 'deactivated'

const timeFormatter = new Intl.DateTimeFormat('en', { hour: '2-digit', minute: '2-digit', hour12: false })
const dayTimeFormatter = new Intl.DateTimeFormat('en', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit', hour12: false })

/** `lockoutEnd` (UTC) as local time: just `10:15` when it is today, `15 Oct, 10:15` otherwise. Display only: whether the account is locked is the server's `isLockedOut`. */
export function formatLockoutEnd(lockoutEnd: string, now: Date = new Date()): string {
  const end = new Date(lockoutEnd)

  if (Number.isNaN(end.getTime())) {
    return ''
  }

  return end.toDateString() === now.toDateString() ? timeFormatter.format(end) : dayTimeFormatter.format(end)
}

export function matchesFilter(account: UserAdmin, filter: AccountFilter): boolean {
  if (filter === 'locked') return account.isLockedOut
  if (filter === 'deactivated') return !account.isActive
  return true
}

export const EMPTY_FILTER_COPY: Record<Exclude<AccountFilter, 'all'>, string> = {
  locked: 'No locked accounts.',
  deactivated: 'No deactivated accounts.',
}
