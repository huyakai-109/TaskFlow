import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { ApiError } from '../../api/client'
import { clearSession, setSession } from '../../shared/lib/authSession'

const { getProjects, createProject } = vi.hoisted(() => ({ getProjects: vi.fn(), createProject: vi.fn() }))

vi.mock('../../api/projects', () => ({ getProjects, createProject }))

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
  it('shows the title TaskFlow with the two tabs as real links, Projects current', async () => {
    renderPage(['ViewTasks'])

    expect(screen.getByRole('heading', { name: 'TaskFlow' })).not.toBeNull()
    const home = screen.getByRole('navigation', { name: 'Home' })
    const projects = within(home).getByRole('link', { name: 'Projects' })
    expect(projects.getAttribute('aria-current')).toBe('page')
    expect(within(home).getByRole('link', { name: 'My tasks' }).getAttribute('href')).toBe('/my-tasks')
    await screen.findByRole('link', { name: /Website Redesign/ })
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
    expect(screen.getAllByRole('button', { name: 'Create project' }).length).toBeGreaterThan(0)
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
