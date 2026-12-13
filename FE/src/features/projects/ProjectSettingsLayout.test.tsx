import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { setAccessToken } from '../../api/client'
import { MANAGER_PERMISSIONS } from '../../test/projectFixtures'
import { TestProject } from '../../test/TestProject'

const api = vi.hoisted(() => ({ getProjectMembers: vi.fn() }))
vi.mock('../../api/projects', () => ({ getProjectMembers: api.getProjectMembers }))

import { ProjectSettingsLayout } from './ProjectSettingsLayout'

const member = (userId: number, role: 'Manager' | 'Member') => ({
  userId,
  userName: `user${userId}`,
  displayName: `Person ${userId}`,
  avatarUrl: null,
  role,
  isActive: true,
  addedAt: '2026-01-01T00:00:00Z',
})

function renderLayout() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter>
        <TestProject project={{ myRole: 'Manager', myPermissions: MANAGER_PERMISSIONS }}>
          <ProjectSettingsLayout />
        </TestProject>
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

beforeEach(() => setAccessToken(`x.${btoa(JSON.stringify({ nameid: '1' }))}.y`))

afterEach(() => {
  cleanup()
  setAccessToken(null)
  vi.clearAllMocks()
})

describe('ProjectSettingsLayout: Leave project (Manager)', () => {
  it('the only Manager: Leave project is disabled and the explanation sits under it, left aligned, about 300px wide', async () => {
    api.getProjectMembers.mockResolvedValue([member(1, 'Manager'), member(2, 'Member')])
    renderLayout()

    const button = screen.getByRole('button', { name: 'Leave project' }) as HTMLButtonElement
    const reason = await screen.findByText('You are the only Manager. Make someone else a Manager before you leave.')

    expect(button.disabled).toBe(true)
    expect(button.getAttribute('aria-describedby')).toBe(reason.id)
    expect(reason.className).toContain('max-w-[300px]')
    expect(reason.className).toContain('text-left')
    expect(reason.className).toContain('text-pretty')
    expect(reason.className).not.toContain('text-right')
    // under the button, in the same left-aligned stack
    expect(button.parentElement?.className).toContain('items-start')
    expect(button.parentElement?.contains(reason)).toBe(true)
  })

  it('with another Manager it is enabled and has no explanation', async () => {
    api.getProjectMembers.mockResolvedValue([member(1, 'Manager'), member(2, 'Manager')])
    renderLayout()

    const button = screen.getByRole('button', { name: 'Leave project' }) as HTMLButtonElement
    await within(button.parentElement as HTMLElement).findByRole('button', { name: 'Leave project' })
    await vi.waitFor(() => expect(button.disabled).toBe(false))
    expect(screen.queryByText(/only Manager/)).toBeNull()
  })

  it('is titled Project settings with General and Members tabs', () => {
    api.getProjectMembers.mockResolvedValue([member(1, 'Manager')])
    renderLayout()

    expect(screen.getByRole('heading', { name: 'Project settings' })).not.toBeNull()
    expect(screen.getByRole('link', { name: 'General' })).not.toBeNull()
    expect(screen.getByRole('link', { name: /^Members/ })).not.toBeNull()
  })
})
