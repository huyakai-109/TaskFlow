import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { ApiError } from '../../api/client'
import type { ExecutionRes, UserAdmin } from '../../api/types'

const { getAccounts, unlockUser, deactivateUser, activateUser, changeUserRole, useAuthSession } = vi.hoisted(() => ({
  getAccounts: vi.fn(),
  unlockUser: vi.fn(),
  deactivateUser: vi.fn(),
  activateUser: vi.fn(),
  changeUserRole: vi.fn(),
  useAuthSession: vi.fn(),
}))

vi.mock('../../api/users', () => ({
  getAccounts,
  unlockUser,
  deactivateUser,
  activateUser,
  changeUserRole,
  createUser: vi.fn(),
  resetUserPassword: vi.fn(),
}))
vi.mock('../../shared/hooks/useAuthSession', () => ({ useAuthSession }))

import { AccountsPage } from './AccountsPage'

function apiError(status: number, errorCode: string): ApiError {
  const body: ExecutionRes = { success: false, errorCode, error: null, validates: null }
  return new ApiError(status, body, 'request failed')
}

function account(overrides: Partial<UserAdmin> & Pick<UserAdmin, 'id' | 'userName'>): UserAdmin {
  return {
    displayName: null,
    role: 'Member',
    isActive: true,
    deactivatedAt: null,
    mustChangePassword: false,
    isLockedOut: false,
    lockoutEnd: null,
    accessFailedCount: 0,
    soleManagerOfProjectCount: 0,
    createdAt: '2026-01-01T00:00:00Z',
    avatarUrl: null,
    ...overrides,
  }
}

const LOCKED = account({ id: 2, userName: 'member1', displayName: 'Member One', isLockedOut: true, lockoutEnd: '2099-01-01T10:15:00Z', accessFailedCount: 5 })
const FAILED = account({ id: 3, userName: 'sam', accessFailedCount: 2 })
const PLAIN = account({ id: 4, userName: 'dario' })
const OFF = account({ id: 5, userName: 'olduser', isActive: false, deactivatedAt: '2026-02-01T00:00:00Z' })
const SELF = account({ id: 1, userName: 'admin', role: 'Admin' })
const ALL = [LOCKED, FAILED, PLAIN, OFF, SELF]

function renderPage() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const invalidate = vi.spyOn(queryClient, 'invalidateQueries')
  render(
    <QueryClientProvider client={queryClient}>
      <AccountsPage />
    </QueryClientProvider>,
  )
  return { invalidate }
}

function row(userName: string): HTMLElement {
  return screen.getByText(`@${userName}`).closest('tr') as HTMLElement
}

beforeEach(() => {
  useAuthSession.mockReturnValue({ userId: 1, permissions: ['ManageUsers'], status: 'authenticated' })
  getAccounts.mockResolvedValue(ALL)
})

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
})

describe('AccountsPage — data source and states', () => {
  it('lists from the accounts endpoint', async () => {
    renderPage()

    await screen.findByText('@member1')
    expect(getAccounts).toHaveBeenCalledTimes(1)
  })

  it('shows loading, then the mapped error copy with a retry', async () => {
    getAccounts.mockRejectedValue(apiError(500, 'User.Accounts.Exception'))
    renderPage()

    expect(screen.getByRole('status').textContent).toMatch(/loading accounts/i)
    const alert = await screen.findByRole('alert')
    expect(alert.textContent).toMatch(/account list could not be loaded/i)
    expect(within(alert).getByRole('button', { name: 'Try again' })).not.toBeNull()
  })
})

describe('AccountsPage — status cell', () => {
  it('shows the Locked badge with the local until-time and the reason, a failed count for unlocked accounts, and Active/Deactivated', async () => {
    renderPage()
    await screen.findByText('@member1')

    expect(within(row('member1')).getByText(/^Locked until /)).not.toBeNull()
    expect(within(row('member1')).getByText('Too many wrong passwords')).not.toBeNull()
    expect(within(row('member1')).queryByText('Active')).toBeNull()

    expect(within(row('sam')).getByText('Active')).not.toBeNull()
    expect(within(row('sam')).getByText('2 failed sign-ins')).not.toBeNull()

    expect(within(row('dario')).queryByText(/failed sign-ins/)).toBeNull()
    expect(within(row('olduser')).getByText('Deactivated')).not.toBeNull()
  })
})

describe('AccountsPage — Unlock', () => {
  it('is offered only on locked rows', async () => {
    renderPage()
    await screen.findByText('@member1')

    expect(screen.getAllByRole('button', { name: 'Unlock' })).toHaveLength(1)
    expect(within(row('member1')).getByRole('button', { name: 'Unlock' })).not.toBeNull()
  })

  it('calls the unlock endpoint, toasts, and refetches the list', async () => {
    unlockUser.mockResolvedValue({ ...LOCKED, isLockedOut: false, lockoutEnd: null, accessFailedCount: 0 })
    const { invalidate } = renderPage()
    await screen.findByText('@member1')

    fireEvent.click(within(row('member1')).getByRole('button', { name: 'Unlock' }))

    expect((await screen.findByRole('alert')).textContent).toContain('Unlocked @member1. They can sign in again with their current password.')
    expect(unlockUser).toHaveBeenCalledWith(2)
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['accounts'] })
  })

  it.each([
    ['User.Unlock.NotFound', /no longer exists/i],
    ['User.Unlock.Conflict', /changed this account.*refreshed/i],
    ['User.Unlock.Exception', /could not be unlocked/i],
  ])('shows the %s copy and refreshes the stale list', async (code, copy) => {
    unlockUser.mockRejectedValue(apiError(400, code))
    const { invalidate } = renderPage()
    await screen.findByText('@member1')

    fireEvent.click(within(row('member1')).getByRole('button', { name: 'Unlock' }))

    await waitFor(() => expect(screen.getByRole('alert').textContent).toMatch(copy))
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['accounts'] })
  })
})

describe('AccountsPage — filter chips', () => {
  it('counts over the loaded list and filters client-side', async () => {
    renderPage()
    await screen.findByText('@member1')

    expect(screen.getByRole('button', { name: 'All 5' }).getAttribute('aria-pressed')).toBe('true')
    expect(screen.getByRole('button', { name: 'Locked 1' })).not.toBeNull()
    expect(screen.getByRole('button', { name: 'Deactivated 1' })).not.toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Locked 1' }))
    expect(screen.queryByText('@sam')).toBeNull()
    expect(screen.getByText('@member1')).not.toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Deactivated 1' }))
    expect(screen.getByText('@olduser')).not.toBeNull()
    expect(screen.queryByText('@member1')).toBeNull()
    expect(getAccounts).toHaveBeenCalledTimes(1)
  })

  it('shows the dashed empty state with filter-specific copy', async () => {
    getAccounts.mockResolvedValue([PLAIN, SELF])
    renderPage()
    await screen.findByText('@dario')

    fireEvent.click(screen.getByRole('button', { name: 'Locked 0' }))
    expect(screen.getByText('No locked accounts.')).not.toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Deactivated 0' }))
    expect(screen.getByText('No deactivated accounts.')).not.toBeNull()
  })
})

describe('AccountsPage — existing actions', () => {
  it('disables Deactivate on the signed-in account with the existing tooltip, and not on others', async () => {
    renderPage()
    await screen.findByText('@admin')

    const own = within(row('admin')).getByRole('button', { name: 'Deactivate' }) as HTMLButtonElement
    expect(own.disabled).toBe(true)
    expect(own.title).toBe('You cannot deactivate your own account')
    expect((within(row('dario')).getByRole('button', { name: 'Deactivate' }) as HTMLButtonElement).disabled).toBe(false)
    expect(within(row('olduser')).getByRole('button', { name: 'Reactivate' })).not.toBeNull()
  })
})

describe('AccountsPage — failed role change and deactivate/reactivate refresh the list', () => {
  it('refetches GET users/accounts after a failed role change and shows the existing copy', async () => {
    changeUserRole.mockRejectedValue(apiError(400, 'User.ChangeRole.Conflict'))
    const { invalidate } = renderPage()
    await screen.findByText('@dario')

    fireEvent.change(within(row('dario')).getByRole('combobox'), { target: { value: 'Manager' } })

    await waitFor(() => expect(screen.getByRole('alert').textContent).toMatch(/refreshing it now/i))
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['accounts'] })
    await waitFor(() => expect(getAccounts).toHaveBeenCalledTimes(2))
  })

  it('refetches the list after a failed deactivate', async () => {
    deactivateUser.mockRejectedValue(apiError(400, 'User.Deactivate.Conflict'))
    const { invalidate } = renderPage()
    await screen.findByText('@dario')

    fireEvent.click(within(row('dario')).getByRole('button', { name: 'Deactivate' }))

    await waitFor(() => expect(screen.getByRole('alert').textContent).toMatch(/refreshing it now/i))
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['accounts'] })
    await waitFor(() => expect(getAccounts).toHaveBeenCalledTimes(2))
  })

  it('refetches the list after a failed reactivate', async () => {
    activateUser.mockRejectedValue(apiError(400, 'User.Activate.Conflict'))
    const { invalidate } = renderPage()
    await screen.findByText('@olduser')

    fireEvent.click(within(row('olduser')).getByRole('button', { name: 'Reactivate' }))

    await waitFor(() => expect(screen.getByRole('alert').textContent).toMatch(/refreshing it now/i))
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['accounts'] })
    await waitFor(() => expect(getAccounts).toHaveBeenCalledTimes(2))
  })
})

describe('AccountsPage — sole-manager wording (f12 §11, approved mock section 9)', () => {
  const SOLE = account({ id: 6, userName: 'lead', displayName: 'Lead Person', soleManagerOfProjectCount: 2 })
  const SOLE_OFF = account({ id: 7, userName: 'gone', displayName: 'Gone Person', isActive: false, deactivatedAt: '2026-02-01T00:00:00Z', soleManagerOfProjectCount: 3 })

  beforeEach(() => {
    getAccounts.mockResolvedValue([...ALL, SOLE, SOLE_OFF])
  })

  it('asks before deactivating the only manager of projects, in words and with a count only', async () => {
    deactivateUser.mockResolvedValue({ ...SOLE, isActive: false })
    renderPage()
    await screen.findByText('@lead')

    fireEvent.click(within(row('lead')).getByRole('button', { name: 'Deactivate' }))

    const dialog = screen.getByRole('alertdialog')
    expect(within(dialog).getByRole('heading', { name: 'Deactivate Lead Person?' })).not.toBeNull()
    expect(dialog.textContent).toContain('Lead Person is the only manager of 2 project(s).')
    expect(dialog.textContent).toContain('those projects keep working but nobody can manage their members or plan their work')
    expect(dialog.textContent).toContain('reactivate Lead Person')
    expect(deactivateUser).not.toHaveBeenCalled()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Deactivate' }))

    await waitFor(() => expect(deactivateUser).toHaveBeenCalledWith(6))
    expect(screen.queryByRole('alertdialog')).toBeNull()
  })

  it('Cancel and Esc leave the account active', async () => {
    renderPage()
    await screen.findByText('@lead')

    fireEvent.click(within(row('lead')).getByRole('button', { name: 'Deactivate' }))
    fireEvent.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByRole('alertdialog')).toBeNull()

    fireEvent.click(within(row('lead')).getByRole('button', { name: 'Deactivate' }))
    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.queryByRole('alertdialog')).toBeNull()
    expect(deactivateUser).not.toHaveBeenCalled()
  })

  it('deactivates directly, with no dialog, when the account manages no project alone', async () => {
    deactivateUser.mockResolvedValue({ ...PLAIN, isActive: false })
    renderPage()
    await screen.findByText('@dario')

    fireEvent.click(within(row('dario')).getByRole('button', { name: 'Deactivate' }))

    expect(screen.queryByRole('alertdialog')).toBeNull()
    await waitFor(() => expect(deactivateUser).toHaveBeenCalledTimes(1))
  })

  it('a deactivated sole manager shows the warning tag, the hint, and Reactivate beside it', async () => {
    renderPage()
    await screen.findByText('@gone')

    const gone = row('gone')
    expect(within(gone).getByText('Only manager of 3 project(s)')).not.toBeNull()
    expect(within(gone).getByText('Reactivate to restore management of those projects.')).not.toBeNull()
    expect(within(gone).getAllByRole('button', { name: 'Reactivate' })).toHaveLength(1)
    // the plain deactivated row has no tag
    expect(within(row('olduser')).queryByText(/Only manager of/)).toBeNull()
  })
})
