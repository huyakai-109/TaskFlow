import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { ApiError } from '../../api/client'
import { setAccessToken } from '../../api/client'
import { MANAGER_PERMISSIONS, MEMBER_PERMISSIONS } from '../../test/projectFixtures'
import { TestProject } from '../../test/TestProject'
import type { ProjectMember } from '../../api/types'

const api = vi.hoisted(() => ({
  getProjectMembers: vi.fn(),
  getMemberCandidates: vi.fn(),
  addProjectMember: vi.fn(),
  changeProjectMemberRole: vi.fn(),
  removeProjectMember: vi.fn(),
  getTaskPage: vi.fn(),
}))

vi.mock('../../api/projects', () => ({
  getProjectMembers: api.getProjectMembers,
  getMemberCandidates: api.getMemberCandidates,
  addProjectMember: api.addProjectMember,
  changeProjectMemberRole: api.changeProjectMemberRole,
  removeProjectMember: api.removeProjectMember,
}))
vi.mock('../../api/tasks', () => ({ getTaskPage: api.getTaskPage }))

import { ProjectMembersPage } from './ProjectMembersPage'

function member(userId: number, overrides: Partial<ProjectMember> = {}): ProjectMember {
  return { userId, userName: `user${userId}`, displayName: `Person ${userId}`, avatarUrl: null, role: 'Member', isActive: true, addedAt: '2026-01-01T00:00:00Z', ...overrides }
}

const page = (totalItems: number) => ({ success: true, result: [], pagination: { totalItems } })

function renderPage(permissions: string[], myRole: 'Manager' | 'Member' = 'Manager') {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter>
        <TestProject project={{ myRole, myPermissions: permissions }}>
          <ProjectMembersPage />
        </TestProject>
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

beforeEach(() => {
  // The signed-in user is id 1 (the token's `nameid` claim).
  setAccessToken(`x.${btoa(JSON.stringify({ nameid: '1' }))}.y`)
  api.getProjectMembers.mockResolvedValue([member(1, { role: 'Manager' }), member(2), member(3, { isActive: false })])
  api.getTaskPage.mockResolvedValue(page(0))
})

afterEach(() => {
  cleanup()
  setAccessToken(null)
  vi.clearAllMocks()
})

describe('ProjectMembersPage as a project Manager (approved mock sections 4 and 5)', () => {
  it('lists members with an inline role dropdown, the Inactive tag, and Remove', async () => {
    renderPage(MANAGER_PERMISSIONS)

    expect(await screen.findByLabelText('Role for Person 2')).not.toBeNull()
    expect((screen.getByLabelText('Role for Person 2') as HTMLSelectElement).value).toBe('Member')
    expect(screen.getByText('Inactive')).not.toBeNull()
    expect(screen.getByRole('button', { name: 'Remove Person 3' })).not.toBeNull()
    expect(screen.getByRole('button', { name: 'Add member' })).not.toBeNull()
  })

  it('the only Manager keeps no usable dropdown or Remove, and the reason sits on the row', async () => {
    renderPage(MANAGER_PERMISSIONS)

    const select = (await screen.findByLabelText('Role for Person 1')) as HTMLSelectElement
    expect(select.disabled).toBe(true)
    expect((screen.getByRole('button', { name: 'Remove Person 1' }) as HTMLButtonElement).disabled).toBe(true)
    expect(screen.getByText('Only Manager. Make someone else a Manager first.')).not.toBeNull()
    // other rows stay usable
    expect((screen.getByLabelText('Role for Person 2') as HTMLSelectElement).disabled).toBe(false)
  })

  it('with two Managers neither is guarded', async () => {
    api.getProjectMembers.mockResolvedValue([member(1, { role: 'Manager' }), member(2, { role: 'Manager' })])
    renderPage(MANAGER_PERMISSIONS)

    expect(((await screen.findByLabelText('Role for Person 1')) as HTMLSelectElement).disabled).toBe(false)
    expect(screen.queryByText('Only Manager. Make someone else a Manager first.')).toBeNull()
  })

  it('changing a role sends the role with the project version', async () => {
    api.changeProjectMemberRole.mockResolvedValue({})
    renderPage(MANAGER_PERMISSIONS)

    fireEvent.change(await screen.findByLabelText('Role for Person 2'), { target: { value: 'Manager' } })

    await waitFor(() => expect(api.changeProjectMemberRole).toHaveBeenCalledWith(1, 2, 'Manager', 'v1'))
  })

  it('shows the server\'s refusal in words when the role change conflicts', async () => {
    api.changeProjectMemberRole.mockRejectedValue(new ApiError(409, { success: false, errorCode: 'Project.Members.Conflict' }, 'conflict'))
    renderPage(MANAGER_PERMISSIONS)

    fireEvent.change(await screen.findByLabelText('Role for Person 2'), { target: { value: 'Manager' } })

    expect(await screen.findByText(/changed|try again|retry/i)).not.toBeNull()
  })
})

describe('ProjectMembersPage as a project Member', () => {
  it('is a read-only list: no dropdowns, no Add, no Remove', async () => {
    renderPage(MEMBER_PERMISSIONS, 'Member')

    expect(await screen.findByText('Person 2')).not.toBeNull()
    expect(screen.queryByRole('combobox')).toBeNull()
    expect(screen.queryByRole('button', { name: /add member/i })).toBeNull()
    expect(screen.queryByRole('button', { name: /^Remove/ })).toBeNull()
    expect(screen.getByText('Inactive')).not.toBeNull()
  })
})

describe('Remove member dialog (approved mock section 6, R11)', () => {
  function impactFor(counts: { backlog?: number; todo?: number; inProgress?: number; review?: number; reviewing?: number }) {
    api.getTaskPage.mockImplementation(async (options: { assigneeId?: number; reviewerId?: number; status: string }) => {
      if (options.reviewerId !== undefined) return page(counts.reviewing ?? 0)
      if (options.status === 'Backlog') return page(counts.backlog ?? 0)
      if (options.status === 'Todo') return page(counts.todo ?? 0)
      if (options.status === 'InProgress') return page(counts.inProgress ?? 0)
      return page(counts.review ?? 0)
    })
  }

  it('counts the member\'s work from the existing list BEFORE any removal request', async () => {
    impactFor({ backlog: 1, todo: 1, inProgress: 2, review: 1, reviewing: 3 })
    renderPage(MANAGER_PERMISSIONS)

    fireEvent.click(await screen.findByRole('button', { name: 'Remove Person 2' }))
    const dialog = await screen.findByRole('alertdialog')

    expect(await within(dialog).findByText(/2 tasks become unassigned/)).not.toBeNull()
    expect(within(dialog).getByText(/2 tasks in progress return to Todo, unassigned/)).not.toBeNull()
    expect(within(dialog).getByText(/1 task they holds in Review returns to Todo/)).not.toBeNull()
    expect(within(dialog).getByText(/3 reviews they were doing are released/)).not.toBeNull()
    expect(api.removeProjectMember).not.toHaveBeenCalled()
    // queried for this member in this project only
    expect(api.getTaskPage).toHaveBeenCalledWith(expect.objectContaining({ projectId: 1, assigneeId: 2, status: 'InProgress', length: 1 }), expect.anything())
    expect(api.getTaskPage).toHaveBeenCalledWith(expect.objectContaining({ projectId: 1, reviewerId: 2, status: 'Review' }), expect.anything())
  })

  it('says there is nothing to change when the member has no open work', async () => {
    renderPage(MANAGER_PERMISSIONS)

    fireEvent.click(await screen.findByRole('button', { name: 'Remove Person 2' }))

    expect(await screen.findByText(/no open work in this project to change/)).not.toBeNull()
  })

  it('keeps Remove disabled until the counts are in, and when they fail offers a retry and removes nothing', async () => {
    api.getTaskPage.mockRejectedValue(new ApiError(500, null, 'Server error'))
    renderPage(MANAGER_PERMISSIONS)

    fireEvent.click(await screen.findByRole('button', { name: 'Remove Person 2' }))
    const dialog = await screen.findByRole('alertdialog')

    expect(await within(dialog).findByText(/Could not check their open work, so nothing was removed/)).not.toBeNull()
    expect((within(dialog).getByRole('button', { name: 'Remove Person 2' }) as HTMLButtonElement).disabled).toBe(true)
    expect(within(dialog).getByRole('button', { name: 'Try again' })).not.toBeNull()
  })

  it('removes with the project version, then closes and tells the user', async () => {
    api.removeProjectMember.mockResolvedValue({ unassignedTaskIds: [], returnedToTodoTaskIds: [], steppedOffReviewTaskIds: [], projectVersion: 'v2' })
    renderPage(MANAGER_PERMISSIONS)

    fireEvent.click(await screen.findByRole('button', { name: 'Remove Person 2' }))
    const dialog = await screen.findByRole('alertdialog')
    await within(dialog).findByText(/no open work/)
    fireEvent.click(within(dialog).getByRole('button', { name: 'Remove Person 2' }))

    await waitFor(() => expect(api.removeProjectMember).toHaveBeenCalledWith(1, 2, 'v1'))
    await waitFor(() => expect(screen.queryByRole('alertdialog')).toBeNull())
    expect(screen.getByText('Removed Person 2 from Website Redesign.')).not.toBeNull()
  })

  it('Esc cancels without removing, and focus returns to the Remove button that opened it', async () => {
    renderPage(MANAGER_PERMISSIONS)

    const trigger = await screen.findByRole('button', { name: 'Remove Person 2' })
    trigger.focus()
    fireEvent.click(trigger)
    await screen.findByRole('alertdialog')

    fireEvent.keyDown(document, { key: 'Escape' })

    await waitFor(() => expect(screen.queryByRole('alertdialog')).toBeNull())
    expect(api.removeProjectMember).not.toHaveBeenCalled()
    expect(document.activeElement).toBe(trigger)
  })

  it('shows the server\'s LastManager refusal in words and keeps the dialog open', async () => {
    api.removeProjectMember.mockRejectedValue(new ApiError(400, { success: false, errorCode: 'Project.Members.LastManager' }, 'x'))
    renderPage(MANAGER_PERMISSIONS)

    fireEvent.click(await screen.findByRole('button', { name: 'Remove Person 2' }))
    const dialog = await screen.findByRole('alertdialog')
    await within(dialog).findByText(/no open work/)
    fireEvent.click(within(dialog).getByRole('button', { name: 'Remove Person 2' }))

    expect(await within(dialog).findByRole('alert')).not.toBeNull()
    expect(screen.getByRole('alertdialog')).not.toBeNull()
  })
})

describe('Add member dialog (approved mock section 5, Q9)', () => {
  const candidates = [
    { id: 10, userName: 'dan.k', displayName: 'Dan', avatarUrl: null },
    { id: 11, userName: 'dan.l', displayName: 'Dan', avatarUrl: null },
  ]

  it('does not search before 2 characters, then lists people with @userName so equal names can be told apart', async () => {
    api.getMemberCandidates.mockResolvedValue(candidates)
    renderPage(MANAGER_PERMISSIONS)
    fireEvent.click(await screen.findByRole('button', { name: 'Add member' }))
    const dialog = screen.getByRole('dialog')
    const input = within(dialog).getByRole('combobox', { name: /search/i })

    fireEvent.change(input, { target: { value: 'd' } })
    expect(within(dialog).getByText('Type at least 2 characters.')).not.toBeNull()
    await act(async () => {
      await new Promise((r) => setTimeout(r, 300))
    })
    expect(api.getMemberCandidates).not.toHaveBeenCalled()

    fireEvent.change(input, { target: { value: 'da' } })
    expect(await within(dialog).findByText('@dan.k', undefined, { timeout: 2000 })).not.toBeNull()
    expect(within(dialog).getByText('@dan.l')).not.toBeNull()
    expect(api.getMemberCandidates).toHaveBeenCalledWith(1, 'da', expect.anything())
  })

  it('adds the highlighted person with the default role Member and the project version', async () => {
    api.getMemberCandidates.mockResolvedValue(candidates)
    api.addProjectMember.mockResolvedValue(member(11, { displayName: 'Dan', userName: 'dan.l' }))
    renderPage(MANAGER_PERMISSIONS)
    fireEvent.click(await screen.findByRole('button', { name: 'Add member' }))
    const dialog = screen.getByRole('dialog')
    const input = within(dialog).getByRole('combobox', { name: /search/i })

    expect((within(dialog).getByLabelText('Role in this project') as HTMLSelectElement).value).toBe('Member')
    fireEvent.change(input, { target: { value: 'dan' } })
    await within(dialog).findByText('@dan.l', undefined, { timeout: 2000 })
    fireEvent.keyDown(input, { key: 'ArrowDown' })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Add Dan' }))

    await waitFor(() => expect(api.addProjectMember).toHaveBeenCalledWith(1, 11, 'Member', 'v1'))
  })

  it('says no one matches when the search is empty', async () => {
    api.getMemberCandidates.mockResolvedValue([])
    renderPage(MANAGER_PERMISSIONS)
    fireEvent.click(await screen.findByRole('button', { name: 'Add member' }))
    const dialog = screen.getByRole('dialog')

    fireEvent.change(within(dialog).getByRole('combobox', { name: /search/i }), { target: { value: 'zzz' } })

    expect(await within(dialog).findByText(/No one matches/, undefined, { timeout: 2000 })).not.toBeNull()
    expect((within(dialog).getByRole('button', { name: 'Add member' }) as HTMLButtonElement).disabled).toBe(true)
  })
})
