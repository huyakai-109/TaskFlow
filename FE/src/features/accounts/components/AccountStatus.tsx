import clsx from 'clsx'
import type { ReactNode } from 'react'

import type { UserAdmin } from '../../../api/types'
import { LockIcon } from '../../../shared/components/LockIcon'
import { formatLockoutEnd, hasOrphanedProjects } from '../utils/accountStatus'

const badgeClass = 'inline-flex max-w-full items-center gap-[6px] rounded-pill px-[10px] py-px text-[length:var(--font-size-xs)] leading-5 font-semibold'
const subClass = 'text-[length:var(--font-size-xs)] leading-4 text-text-muted'

/**
 * The Status cell (f12 mock `docs/design/mocks/f12-accounts-mock.html`). What
 * shows is decided by the server's flags (`isActive`, `isLockedOut`,
 * `accessFailedCount`); `lockoutEnd` is only formatted for display.
 *
 * f12 §4.5/§11: a deactivated account that is the only active Manager of
 * `soleManagerOfProjectCount` projects gets the warning tag "Only manager of N
 * project(s)", the hint to reactivate, and `action` (the Activate button)
 * beside the hint. Admin sees a count only, never project names.
 */
export function AccountStatus({ account, action }: { account: UserAdmin; action?: ReactNode }) {
  const until = account.lockoutEnd === null ? '' : formatLockoutEnd(account.lockoutEnd)

  return (
    <span className="flex flex-col items-start gap-1 max-[600px]:flex-row max-[600px]:flex-wrap max-[600px]:items-center max-[600px]:gap-x-[var(--space-2)]">
      {account.isActive ? (
        !account.isLockedOut && <span className={clsx(badgeClass, 'bg-success-surface text-success')}>Active</span>
      ) : (
        <span className={clsx(badgeClass, 'bg-danger-surface text-danger')}>Deactivated</span>
      )}
      {account.isLockedOut && (
        <>
          <span className={clsx(badgeClass, 'bg-warning-surface text-warning')}>
            <LockIcon />
            {until === '' ? 'Locked' : `Locked until ${until}`}
          </span>
          <span className={clsx(subClass, 'max-[600px]:basis-full')}>Too many wrong passwords</span>
        </>
      )}
      {hasOrphanedProjects(account) && (
        <>
          <span className={clsx(badgeClass, 'bg-warning-surface text-warning')}>Only manager of {account.soleManagerOfProjectCount} project(s)</span>
          <span className={clsx(subClass, 'max-[600px]:basis-full')}>Reactivate to restore management of those projects.</span>
          {action}
        </>
      )}
      {!account.isLockedOut && account.accessFailedCount > 0 && (
        <span className={subClass}>{account.accessFailedCount} failed sign-ins</span>
      )}
    </span>
  )
}
