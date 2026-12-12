import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { ApiError, setAccessToken } from '../../api/client'
import { clearSession, setSession } from '../../shared/lib/authSession'

const { getProjects, createProject, getProject, getProjectMembers, removeProjectMember, getTaskPage } = vi.hoisted(() => ({
  getProjects: vi.fn(),
  createProject: vi.fn(),
  getProject: vi.fn(),
  getProjectMembers: vi.fn(),
  removeProjectMember: vi.fn(),
  getTaskPage: vi.fn(),
}))

vi.mock('../../api/projects', () => ({ getProjects, createProject, getProject, getProjectMembers, removeProjectMember }))
vi.mock('../../api/tasks', () => ({ getTaskPage }))

import { ProjectsPage } from './ProjectsPage'

const PROJECTS = [
  { id: 1, name: 'Website Redesign', description: 'New marketing site', myRole: 'Manager', memberCount: 4, openTaskCount: 12, createdAt: '2026-01-01T00:00:00Z' },
  { id: 2, name: 'Mobile App', description: null, myRole: 'Member', memberCount: 1, openTaskCount: 0, createdAt: '2026-01-01T00:00:00Z' },
]

function renderPage(permissions: string[]) {
  act(() => setSession(permissions))
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={['/projects']}>
        <Routes>
          <Route path="/projects" element={<ProjectsPage />} />
          <Route path="/my-tasks" element={<p>my tasks tab</p>} />
          <Route path="/projects/:projectId/board" element={<p>board of the project</p>} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

beforeEach(() => {
  getProjects.mockResolvedValue(PROJECTS)
})

afterEach(() => {
  cleanup()
  clearSession()
  vi.clearAllMocks()
})

describe('ProjectsPage, Home level Projects tab (f12 approved shell mock, sections 3 and 6)', () => {
  it('shows the Projects title and, next to it, Create project for a creator', async () => {
    renderPage(['CreateProjects'])

    expect(screen.getByRole('heading', { name: 'Projects' })).not.toBeNull()
    await screen.findByRole('link', { name: /Website Redesign/ })
    const create = screen.getByRole('button', { name: 'Create project' })
    expect(create.querySelector('svg path[d="M5 12h14"]')).not.toBeNull() // leading Lucide plus
  })

  it('lists my projects as cards with description, my role and "N members · M open"; a missing description is a dash', async () => {
    renderPage(['ViewTasks'])

    const web = await screen.findByRole('link', { name: /Website Redesign/ })
    expect(web.getAttribute('href')).toBe('/projects/1/board')
    expect(within(web).getByText('New marketing site')).not.toBeNull()
    expect(within(web).getByText('Manager')).not.toBeNull()
    expect(within(web).getByText('4 members · 12 open')).not.toBeNull()

    const mobile = screen.getByRole('link', { name: /Mobile App/ })
    expect(within(mobile).getByText('Member')).not.toBeNull()
    expect(within(mobile).getByText('—')).not.toBeNull()
    // singular, and zero prints as 0
    expect(within(mobile).getByText('1 member · 0 open')).not.toBeNull()
  })

  it('a card opens that project\'s board', async () => {
    renderPage(['ViewTasks'])

    fireEvent.click(await screen.findByRole('link', { name: /Mobile App/ }))

    expect(await screen.findByText('board of the project')).not.toBeNull()
  })

  it('shows Create project only with the system CreateProjects permission', async () => {
    renderPage(['ViewTasks'])
    await screen.findByRole('link', { name: /Mobile App/ })
    expect(screen.queryByRole('button', { name: 'Create project' })).toBeNull()

    cleanup()
    renderPage(['CreateProjects'])
    await screen.findByRole('link', { name: /Mobile App/ })
    expect(screen.getAllByRole('button', { name: 'Create project' }).length).toBeGreaterThan(0)
  })

  it('empty state for a user with no project: no Create button for a non-creator', async () => {
    getProjects.mockResolvedValue([])
    renderPage(['ViewTasks'])

    expect(await screen.findByText('You’re not in any project yet')).not.toBeNull()
    expect(screen.getByText('Ask a project manager to add you.')).not.toBeNull()
    expect(screen.queryByRole('button', { name: 'Create project' })).toBeNull()
  })

  it('empty state offers Create project to a creator', async () => {
    getProjects.mockResolvedValue([])
    renderPage(['CreateProjects'])

    expect(await screen.findByText('If you may create projects, start one here.')).not.toBeNull()
    expect(screen.getAllByRole('button', { name: 'Create project' })).toHaveLength(1)
  })

  it('shows an error with a retry when the list cannot be loaded', async () => {
    getProjects.mockRejectedValue(new ApiError(500, null, 'Server error'))
    renderPage(['ViewTasks'])

    expect(await screen.findByRole('alert')).not.toBeNull()
    expect(screen.getByRole('button', { name: 'Try again' })).not.toBeNull()
  })

  it('creating a project validates the name, then opens the new project\'s board', async () => {
    createProject.mockResolvedValue({ id: 9, name: 'Portal', description: null, version: 'v', myRole: 'Manager', myPermissions: [], memberCount: 1, createdAt: '' })
    renderPage(['CreateProjects'])
    await screen.findByRole('link', { name: /Mobile App/ })

    fireEvent.click(screen.getAllByRole('button', { name: 'Create project' })[0])
    const dialog = screen.getByRole('dialog')
    const submit = within(dialog).getByRole('button', { name: 'Create project' }) as HTMLButtonElement
    expect(submit.disabled).toBe(true)
    expect(within(dialog).getByText('0 / 100')).not.toBeNull()

    fireEvent.change(within(dialog).getByLabelText(/^Name/), { target: { value: '  Portal  ' } })
    expect(submit.disabled).toBe(false)
    fireEvent.click(submit)

    expect(await screen.findByText('board of the project')).not.toBeNull()
    expect(createProject).toHaveBeenCalledWith({ name: 'Portal', description: null })
  })
})

describe('Project card menu: Leave project (f12 approved shell mock, sections 9 and 10)', () => {
  const member = (userId: number, role: 'Manager' | 'Member') => ({
    userId,
    userName: `user${userId}`,
    displayName: `Person ${userId}`,
    avatarUrl: null,
    role,
    isActive: true,
    addedAt: '2026-01-01T00:00:00Z',
  })

  beforeEach(() => {
    setAccessToken(`x.${btoa(JSON.stringify({ nameid: '1' }))}.y`)
    getProject.mockImplementation(async (id: number) => ({ id, name: id === 1 ? 'Website Redesign' : 'Mobile App', version: 'v1', myRole: 'Member', myPermissions: [], memberCount: 2, createdAt: '' }))
    getProjectMembers.mockResolvedValue([member(1, 'Manager'), member(2, 'Manager')])
    getTaskPage.mockResolvedValue({ success: true, result: [], pagination: { totalItems: 0 } })
    removeProjectMember.mockResolvedValue({ unassignedTaskIds: [], returnedToTodoTaskIds: [], steppedOffReviewTaskIds: [], projectVersion: 'v2' })
  })

  afterEach(() => setAccessToken(null))

  it('every card has its own menu button, a sibling of the card link (no button inside a link)', async () => {
    renderPage([])
    const link = await screen.findByRole('link', { name: /Website Redesign/ })
    const button = screen.getByRole('button', { name: 'Actions for Website Redesign' })

    expect(screen.getByRole('button', { name: 'Actions for Mobile App' })).not.toBeNull()
    expect(link.contains(button)).toBe(false)
    expect(button.getAttribute('aria-haspopup')).toBe('menu')
  })

  it('a Member can leave from the menu: confirm dialog, then the leave request carries the project version', async () => {
    renderPage([])
    fireEvent.click(await screen.findByRole('button', { name: 'Actions for Mobile App' }))

    const item = screen.getByRole('menuitem', { name: 'Leave project' })
    expect(item.getAttribute('aria-disabled')).toBe('false')
    // a Member is never held up by the Manager check: the members list is not even read
    expect(getProjectMembers).not.toHaveBeenCalled()
    fireEvent.click(item)

    const dialog = await screen.findByRole('alertdialog')
    expect(within(dialog).getByText('Leave Mobile App?')).not.toBeNull()
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Leave project' }))

    await waitFor(() => expect(removeProjectMember).toHaveBeenCalledWith(2, 1, 'v1'))
  })

  it('a Manager with another Manager can leave too', async () => {
    renderPage([])
    fireEvent.click(await screen.findByRole('button', { name: 'Actions for Website Redesign' }))

    await waitFor(() => expect(screen.getByRole('menuitem', { name: 'Leave project' }).getAttribute('aria-disabled')).toBe('false'))
  })

  it('the only Manager sees it disabled, with the explanation as visible text and no leave request', async () => {
    getProjectMembers.mockResolvedValue([member(1, 'Manager'), member(2, 'Member')])
    renderPage([])
    fireEvent.click(await screen.findByRole('button', { name: 'Actions for Website Redesign' }))

    const item = await screen.findByRole('menuitem', { name: 'Leave project' })
    const reason = await screen.findByText('You are the only Manager. Make someone else a Manager before you leave.')
    expect(item.getAttribute('aria-disabled')).toBe('true')
    expect(item.getAttribute('aria-describedby')).toBe(reason.id)

    fireEvent.click(item)
    expect(screen.queryByRole('alertdialog')).toBeNull()
    expect(removeProjectMember).not.toHaveBeenCalled()
  })

  it('arrow keys and Esc work: Esc closes the menu and returns focus to its button', async () => {
    renderPage([])
    const button = await screen.findByRole('button', { name: 'Actions for Mobile App' })
    button.focus()
    fireEvent.click(button)
    expect(document.activeElement).toBe(screen.getByRole('menuitem', { name: 'Leave project' }))

    fireEvent.keyDown(screen.getByRole('menu'), { key: 'Escape' })

    expect(screen.queryByRole('menu')).toBeNull()
    expect(document.activeElement).toBe(button)
  })
})
