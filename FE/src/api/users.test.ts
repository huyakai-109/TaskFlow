import { afterEach, describe, expect, it, vi } from 'vitest'

const { request } = vi.hoisted(() => ({ request: vi.fn() }))

vi.mock('./client', () => ({ request }))

import { getAccounts, unlockUser } from './users'

afterEach(() => {
  vi.clearAllMocks()
})

describe('Admin account endpoints (f12)', () => {
  it('getAccounts reads GET /users/accounts (not the task-side GET /users) and unwraps the envelope', async () => {
    request.mockResolvedValue({ success: true, result: [{ id: 1, userName: 'admin' }] })

    const accounts = await getAccounts()

    expect(request).toHaveBeenCalledWith('/users/accounts', { signal: undefined })
    expect(accounts).toEqual([{ id: 1, userName: 'admin' }])
  })

  it('unlockUser sends PUT /users/{id}/unlock with no body and returns the updated account', async () => {
    request.mockResolvedValue({ success: true, result: { id: 7, userName: 'member1', isLockedOut: false } })

    const updated = await unlockUser(7)

    expect(request).toHaveBeenCalledWith('/users/7/unlock', { method: 'PUT' })
    expect(updated.isLockedOut).toBe(false)
  })
})
