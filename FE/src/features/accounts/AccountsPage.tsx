import clsx from 'clsx'
import { useState } from 'react'

import { describeError } from '../../api/errorMessages'
import type { AccountRole, UserAdmin } from '../../api/types'
import type { CreatedUser } from '../../api/users'
import { Avatar } from '../../shared/components/Avatar'
import { Button } from '../../shared/components/Button'
import { PlusIcon } from '../../shared/components/LineIcons'
import { useAuthSession } from '../../shared/hooks/useAuthSession'
import { MoveToast } from '../../shared/components/MoveToast'
import { userLabel } from '../../shared/lib/userLabel'

import { AccountFilterChips } from './components/AccountFilterChips'
import { AccountStatus } from './components/AccountStatus'
import { ConfirmDeactivateDialog } from './components/ConfirmDeactivateDialog'
import { CreateUserDialog } from './components/CreateUserDialog'
import { TemporaryPasswordDialog } from './components/TemporaryPasswordDialog'
import { useAccountsQuery } from './hooks/useAccountsQuery'
import {
  useActivateUserMutation,
  useChangeUserRoleMutation,
  useDeactivateUserMutation,
  useResetUserPasswordMutation,
  useUnlockUserMutation,
} from './hooks/useAccountMutations'
import { EMPTY_FILTER_COPY, hasOrphanedProjects, matchesFilter } from './utils/accountStatus'
import type { AccountFilter } from './utils/accountStatus'

const ROLES: AccountRole[] = ['Member', 'Manager', 'Admin']

/**
 * Admin-only account administration (`docs/features/f08-accounts-profile.md`
 * "Admin API", lockout and Unlock from f12; approved visual target
 * `docs/design/mocks/f12-accounts-mock.html`, `docs/design/SPEC.md` §13).
 * Reachable only when the token carries `ManageUsers` (`Sidebar`'s nav item
 * and `router.tsx`'s route guard both gate on the same permission, never a
 * role-string check) — every action still 403s server-side regardless, the
 * client gating is presentation only (`frontend.md` §9). The list comes from
 * `GET users/accounts`: Admin has no access to the task-side `GET users`.
 *
 * Below 601px each table row becomes a card (the same `<table>` elements,
 * restyled), so there is one set of controls in the DOM at every width.
 */
export function AccountsPage() {
  const accountsQuery = useAccountsQuery()
  const { userId } = useAuthSession()
  const [createOpen, setCreateOpen] = useState(false)
  const [revealed, setRevealed] = useState<{ userName: string; temporaryPassword: string } | null>(null)
  const [toastMessage, setToastMessage] = useState<string | null>(null)
  const [filter, setFilter] = useState<AccountFilter>('all')
  const [pendingRowId, setPendingRowId] = useState<number | null>(null)
  const [confirmDeactivate, setConfirmDeactivate] = useState<UserAdmin | null>(null)

  const changeRoleMutation = useChangeUserRoleMutation()
  const deactivateMutation = useDeactivateUserMutation()
  const activateMutation = useActivateUserMutation()
  const resetPasswordMutation = useResetUserPasswordMutation()
  const unlockMutation = useUnlockUserMutation()

  const accounts = accountsQuery.data ?? []
  const counts: Record<AccountFilter, number> = {
    all: accounts.length,
    locked: accounts.filter((account) => matchesFilter(account, 'locked')).length,
    deactivated: accounts.filter((account) => matchesFilter(account, 'deactivated')).length,
  }
  const visible = accounts.filter((account) => matchesFilter(account, filter))

  function handleRoleChange(user: UserAdmin, role: AccountRole) {
    setPendingRowId(user.id)
    changeRoleMutation.mutate(
      { id: user.id, role },
      {
        onSettled: () => setPendingRowId(null),
        onError: (error) => setToastMessage(describeError(error)),
      },
    )
  }

  function handleToggleActive(user: UserAdmin) {
    // f12 §11: deactivating the only active Manager of some projects asks first, in words.
    if (user.isActive && (user.soleManagerOfProjectCount ?? 0) > 0) {
      setConfirmDeactivate(user)
      return
    }

    setPendingRowId(user.id)
    const mutation = user.isActive ? deactivateMutation : activateMutation

    mutation.mutate(user.id, {
      onSettled: () => setPendingRowId(null),
      onError: (error) => setToastMessage(describeError(error)),
    })
  }

  function handleUnlock(user: UserAdmin) {
    setPendingRowId(user.id)
    unlockMutation.mutate(user.id, {
      onSuccess: () => setToastMessage(`Unlocked @${user.userName}. They can sign in again with their current password.`),
      onError: (error) => setToastMessage(describeError(error)),
      onSettled: () => setPendingRowId(null),
    })
  }

  function handleResetPassword(user: UserAdmin) {
    setPendingRowId(user.id)
    resetPasswordMutation.mutate(user.id, {
      onSuccess: (temporaryPassword) => {
        setPendingRowId(null)
        setRevealed({ userName: userLabel(user), temporaryPassword })
      },
      onError: (error) => {
        setPendingRowId(null)
        setToastMessage(describeError(error))
      },
    })
  }

  return (
    <section className="flex flex-col gap-[var(--space-4)]">
      <div className="flex items-center justify-between gap-[var(--space-3)]">
        <h1 className="m-0 text-[length:var(--font-size-display)] font-semibold">Accounts</h1>
        <Button type="button" variant="primary" iconLeft={<PlusIcon />} className="whitespace-nowrap" onClick={() => setCreateOpen(true)}>
          New account
        </Button>
      </div>

      {accountsQuery.isPending && (
        <p role="status" className="text-[length:var(--font-size-sm)] text-text-muted">
          Loading accounts…
        </p>
      )}

      {accountsQuery.isError && (
        <div role="alert" className="flex flex-col items-start gap-[var(--space-3)] rounded-md border border-danger-border bg-danger-surface p-[var(--space-4)] text-danger">
          <p className="m-0">{describeError(accountsQuery.error)}</p>
          <Button type="button" size="sm" onClick={() => accountsQuery.refetch()}>
            Try again
          </Button>
        </div>
      )}

      {accountsQuery.isSuccess && accounts.length === 0 && (
        <p className="text-[length:var(--font-size-sm)] text-text-muted">No accounts yet.</p>
      )}

      {accountsQuery.isSuccess && accounts.length > 0 && (
        <>
          <AccountFilterChips value={filter} counts={counts} onChange={setFilter} />

          {visible.length === 0 && filter !== 'all' && (
            <p className="m-0 rounded-xl border border-dashed border-dashed-border p-[var(--space-5)] text-center text-text-muted">
              {EMPTY_FILTER_COPY[filter]}
            </p>
          )}

          {visible.length > 0 && (
            <table className="w-full table-fixed border-collapse text-[length:var(--font-size-sm)] max-[600px]:block">
              <thead className="max-[600px]:sr-only">
                <tr className="border-b border-border text-left text-text-muted">
                  <th className="w-[26%] py-[var(--space-2)] font-medium">Account</th>
                  <th className="w-[17%] py-[var(--space-2)] font-medium">Role</th>
                  <th className="w-[25%] py-[var(--space-2)] font-medium">Status</th>
                  <th className="w-[32%] py-[var(--space-2)] font-medium">Actions</th>
                </tr>
              </thead>
              <tbody className="max-[600px]:flex max-[600px]:flex-col max-[600px]:gap-[var(--space-2)]">
                {visible.map((user) => {
                  const isSelf = user.id === userId
                  const isRowPending = pendingRowId === user.id

                  return (
                    <tr
                      key={user.id}
                      className={clsx(
                        'border-b border-border align-middle',
                        'max-[600px]:flex max-[600px]:flex-wrap max-[600px]:items-center max-[600px]:gap-x-[var(--space-2)] max-[600px]:gap-y-[var(--space-2)] max-[600px]:rounded-xl max-[600px]:border max-[600px]:bg-surface max-[600px]:p-[var(--space-3)]',
                        user.isLockedOut ? 'bg-warning-surface/35 max-[600px]:border-warning max-[600px]:bg-surface' : 'max-[600px]:border-border',
                      )}
                    >
                      <td className="py-[var(--space-2)] pr-[var(--space-2)] max-[600px]:min-w-0 max-[600px]:flex-1 max-[600px]:p-0">
                        <span className="flex min-w-0 items-center gap-[var(--space-2)]">
                          <Avatar userId={user.id} name={userLabel(user)} avatarUrl={user.avatarUrl} size={28} />
                          <span className="flex min-w-0 flex-col">
                            <span className={clsx('truncate font-semibold', user.isActive ? 'text-text' : 'text-text-muted')}>
                              {userLabel(user)}
                              {isSelf && <span className="font-normal text-text-muted"> (you)</span>}
                            </span>
                            <span className="text-[length:var(--font-size-xs)] leading-4 text-text-muted">@{user.userName}</span>
                          </span>
                        </span>
                      </td>
                      <td className="py-[var(--space-2)] pr-[var(--space-2)] max-[600px]:p-0">
                        <select
                          aria-label={`Role for ${user.userName}`}
                          className="min-h-9 w-full max-w-32 rounded-md border border-border bg-bg px-[var(--space-2)] text-text [font:inherit] disabled:opacity-60 max-[600px]:min-h-11 max-[600px]:w-auto"
                          value={user.role}
                          disabled={isRowPending}
                          onChange={(event) => handleRoleChange(user, event.target.value as AccountRole)}
                        >
                          {ROLES.map((role) => (
                            <option key={role} value={role}>
                              {role}
                            </option>
                          ))}
                        </select>
                      </td>
                      <td className="py-[var(--space-2)] pr-[var(--space-2)] max-[600px]:basis-full max-[600px]:p-0">
                        <AccountStatus
                          account={user}
                          action={
                            <Button
                              type="button"
                              size="sm"
                              variant="primary"
                              className="max-[600px]:min-h-11"
                              disabled={isRowPending}
                              onClick={() => handleToggleActive(user)}
                            >
                              Reactivate
                            </Button>
                          }
                        />
                      </td>
                      <td className="py-[var(--space-2)] max-[600px]:basis-full max-[600px]:p-0">
                        <span className="flex flex-wrap gap-[var(--space-2)]">
                          {user.isLockedOut && (
                            <Button
                              type="button"
                              size="sm"
                              variant="primary"
                              className="max-[600px]:min-h-11"
                              disabled={isRowPending}
                              onClick={() => handleUnlock(user)}
                            >
                              Unlock
                            </Button>
                          )}
                          {!user.isActive && !hasOrphanedProjects(user) && (
                            <Button type="button" size="sm" className="max-[600px]:min-h-11" disabled={isRowPending} onClick={() => handleToggleActive(user)}>
                              Reactivate
                            </Button>
                          )}
                          <Button type="button" size="sm" className="max-[600px]:min-h-11" disabled={isRowPending} onClick={() => handleResetPassword(user)}>
                            Reset password
                          </Button>
                          {user.isActive && (
                            <Button
                              type="button"
                              size="sm"
                              className="max-[600px]:min-h-11"
                              disabled={isRowPending || isSelf}
                              title={isSelf ? 'You cannot deactivate your own account' : undefined}
                              onClick={() => handleToggleActive(user)}
                            >
                              Deactivate
                            </Button>
                          )}
                        </span>
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          )}
        </>
      )}

      {createOpen && (
        <CreateUserDialog
          onClose={() => setCreateOpen(false)}
          onCreated={(created: CreatedUser) => {
            setCreateOpen(false)
            setRevealed({ userName: userLabel(created.user), temporaryPassword: created.temporaryPassword })
          }}
        />
      )}

      {revealed !== null && (
        <TemporaryPasswordDialog userName={revealed.userName} temporaryPassword={revealed.temporaryPassword} onClose={() => setRevealed(null)} />
      )}

      {confirmDeactivate !== null && (
        <ConfirmDeactivateDialog
          account={confirmDeactivate}
          onCancel={() => setConfirmDeactivate(null)}
          onConfirm={() => {
            const user = confirmDeactivate
            setConfirmDeactivate(null)
            setPendingRowId(user.id)
            deactivateMutation.mutate(user.id, {
              onSettled: () => setPendingRowId(null),
              onError: (error) => setToastMessage(describeError(error)),
            })
          }}
        />
      )}

      {toastMessage !== null && <MoveToast message={toastMessage} onDismiss={() => setToastMessage(null)} />}
    </section>
  )
}
