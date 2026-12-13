import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, Outlet, Route, Routes } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { setAccessToken } from '../api/client'
import { clearSession, setSession } from '../shared/lib/authSession'
import { readLastProjectId, writeLastProjectId } from '../shared/lib/lastProject'
import { MANAGER_PERMISSIONS, MEMBER_PERMISSIONS, fakeProject } from '../test/projectFixtures'

const api = vi.hoisted(() => ({
  getBoard: vi.fn(),
  getTaskPage: vi.fn(),
  getOverdueTasks: vi.fn(),
  getTask: vi.fn(),
  getAccounts: vi.fn(),
  getNotifications: vi.fn(),
  getWorkflow: vi.fn(),
  getProjects: vi.fn(),
  getProject: vi.fn(),
  getProjectMembers: vi.fn(),
  getMe: vi.fn(),
  joinScope: vi.fn(),
}))

vi.mock('../api/tasks', () => ({ getBoard: api.getBoard, getTaskPage: api.getTaskPage, getOverdueTasks: api.getOverdueTasks, getTask: api.getTask }))
vi.mock('../api/users', () => ({ getAccounts: api.getAccounts }))
vi.mock('../api/notifications', () => ({ getNotifications: api.getNotifications }))
vi.mock('../api/workflow', () => ({ getWorkflow: api.getWorkflow }))
vi.mock('../api/projects', () => ({ getProjects: api.getProjects, getProject: api.getProject, getProjectMembers: api.getProjectMembers }))
vi.mock('../api/profile', () => ({ getMe: api.getMe }))
vi.mock('../shared/lib/presenceConnection', () => ({
  joinScope: api.joinScope,
  getScopeViewers: () => 'unknown',
  subscribeJoinRefused: () => () => {},
}))
vi.mock('../features/accounts/AccountsPage', () => ({ AccountsPage: () => <p>accounts page</p> }))

import { AppLayout } from './AppLayout'
import { HomeRedirect } from './HomeRedirect'
import { RequirePermission } from './RequirePermission'
import { RequireProjectPermission } from './RequireProjectPermission'
import { RequireTaskAccess } from './RequireTaskAccess'

// f12: the Admin holds `ManageUsers` only; project rights come from the project (`myPermissions`), so the token of a
// Manager/Member only matters for the system gate (`CreateProjects`).
const ADMIN = ['ManageUsers']
const SYSTEM_MANAGER = ['CreateProjects']
const SYSTEM_MEMBER = ['ViewTasks']

const EMPTY_BOARD = { columns: [] }
const EMPTY_PAGE = { success: true, result: [], pagination: { totalItems: 0 } }
const PROJECT_ITEM = { id: 1, name: 'Website Redesign', description: null, myRole: 'Manager', memberCount: 3, openTaskCount: 2, createdAt: '2026-01-01T00:00:00Z' }

beforeEach(() => {
  // jsdom has no matchMedia (useSidebarCollapse).
  vi.stubGlobal('matchMedia', (query: string) => ({ matches: false, media: query, addEventListener: vi.fn(), removeEventListener: vi.fn(), addListener: vi.fn(), removeListener: vi.fn() }))
  window.localStorage.clear()
  api.getBoard.mockResolvedValue(EMPTY_BOARD)
  api.getTaskPage.mockResolvedValue(EMPTY_PAGE)
  api.getOverdueTasks.mockResolvedValue(EMPTY_PAGE)
  api.getAccounts.mockResolvedValue([])
  api.getNotifications.mockResolvedValue(EMPTY_PAGE)
  api.getWorkflow.mockResolvedValue({})
  api.getProjects.mockResolvedValue([PROJECT_ITEM])
  api.getProjectMembers.mockResolvedValue([])
  api.getMe.mockResolvedValue({ id: 1, userName: 'someone', displayName: null, role: 'Member', avatarUrl: null })
})

afterEach(() => {
  cleanup()
  clearSession()
  vi.clearAllMocks()
  vi.unstubAllGlobals()
})

/** Mirrors `router.tsx`'s wiring (the real router is a module-level browser router, so it cannot be mounted in a MemoryRouter). */
function renderApp(path: string, permissions: string[]) {
  act(() => setSession(permissions))
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route element={<AppLayout />}>
            <Route index element={<HomeRedirect />} />
            <Route
              path="accounts"
              element={
                <RequirePermission permission="ManageUsers">
                  <p>accounts page</p>
                </RequirePermission>
              }
            />
            <Route element={<RequireTaskAccess />}>
              <Route path="projects" element={<p>projects page</p>} />
              <Route path="projects/:projectId/board" element={<p>board page</p>} />
              <Route path="projects/:projectId/overdue" element={<p>overdue page</p>} />
              <Route path="projects/:projectId/team-capacity" element={<p>capacity page</p>} />
              <Route path="projects/:projectId/reports" element={<p>reports page</p>} />
              <Route
                path="projects/:projectId/settings"
                element={
                  <RequireProjectPermission permission="ManageProjectMembers" redirectToBoard>
                    <Outlet />
                  </RequireProjectPermission>
                }
              >
                <Route index element={<p>settings page</p>} />
                <Route path="members" element={<p>members page</p>} />
              </Route>
              <Route path="my-tasks" element={<p>my tasks page</p>} />
              <Route path="tasks/:id" element={<p>task page</p>} />
            </Route>
            <Route path="*" element={<p>not found page</p>} />
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

const PROJECT_NAV = ['Board', 'Overdue', 'Team capacity', 'Reports', 'Members']

describe('Admin shell (session with ManageUsers: account administration only)', () => {
  it('lands on /accounts from "/"', async () => {
    renderApp('/', ADMIN)

    expect(await screen.findByText('accounts page')).not.toBeNull()
    expect(screen.queryByText('projects page')).toBeNull()
  })

  it('shows only the Accounts nav item: no switcher, no project nav, no My tasks', () => {
    renderApp('/accounts', ADMIN)

    const nav = screen.getAllByRole('navigation', { name: 'Primary' })[0]
    expect(Array.from(nav.querySelectorAll('a')).map((a) => a.textContent)).toEqual(['Accounts'])
    for (const label of [...PROJECT_NAV, 'Projects', 'Project settings', 'My tasks']) {
      expect(screen.queryByRole('link', { name: label })).toBeNull()
    }
    expect(screen.queryByRole('button', { name: /^Project:/ })).toBeNull()
    expect(screen.queryByRole('button', { name: /all projects/i })).toBeNull()
  })

  it('top bar: logo and name and the avatar menu only; no theme button (approved shell mock, sections 7 and 9)', async () => {
    renderApp('/accounts', ADMIN)

    expect(screen.getByRole('link', { name: 'TaskFlow home' }).getAttribute('href')).toBe('/accounts')
    expect(screen.queryByRole('button', { name: /switch to (light|dark) mode/i })).toBeNull()
    expect(screen.getByRole('link', { name: 'TaskFlow home' }).querySelector('svg')).not.toBeNull() // the AppLogo mark
    expect(screen.getByRole('button', { name: /^Account menu/ })).not.toBeNull()
    expect(screen.queryByRole('link', { name: 'My tasks' })).toBeNull()
    expect(screen.getByRole('navigation', { name: 'Breadcrumb' }).textContent).toBe('')
    await screen.findByText('accounts page')
  })

  it('has no search, New task, notification bell or theme button in the top bar, and keeps the avatar menu', () => {
    renderApp('/accounts', ADMIN)

    expect(screen.queryByLabelText('Search or jump to…')).toBeNull()
    expect(screen.queryByPlaceholderText('Search or jump to…')).toBeNull()
    expect(screen.queryByRole('button', { name: /new task/i })).toBeNull()
    expect(screen.queryByRole('button', { name: /^Notifications/ })).toBeNull()
    expect(screen.queryByRole('button', { name: /switch to (light|dark) mode/i })).toBeNull()
    expect(screen.getByRole('button', { name: /^Account menu/ })).not.toBeNull()
  })

  it('390px drawer: Accounts only', () => {
    renderApp('/accounts', ADMIN)

    fireEvent.click(screen.getByRole('button', { name: 'Open menu' }))
    const drawer = screen.getByRole('dialog', { name: 'Primary navigation' })

    expect(Array.from(drawer.querySelectorAll('a')).map((a) => a.textContent)).toEqual(['Accounts'])
  })

  it.each(['/projects', '/projects/1/board', '/my-tasks', '/tasks/12', '/projects/1/reports', '/projects/1/team-capacity', '/projects/1/overdue'])(
    'redirects %s to /accounts',
    async (path) => {
      renderApp(path, ADMIN)

      expect(await screen.findByText('accounts page')).not.toBeNull()
    },
  )

  it('fires no project, task, notification or presence call; only its own profile may load', async () => {
    renderApp('/projects/1/board', ADMIN)
    await screen.findByText('accounts page')
    await act(async () => {
      await Promise.resolve()
    })

    expect(api.getProjects).not.toHaveBeenCalled()
    expect(api.getProject).not.toHaveBeenCalled()
    expect(api.getProjectMembers).not.toHaveBeenCalled()
    expect(api.getBoard).not.toHaveBeenCalled()
    expect(api.getTaskPage).not.toHaveBeenCalled()
    expect(api.getOverdueTasks).not.toHaveBeenCalled()
    expect(api.getNotifications).not.toHaveBeenCalled()
    expect(api.getWorkflow).not.toHaveBeenCalled()
    expect(api.joinScope).not.toHaveBeenCalled()
  })
})

describe.each([
  ['Manager', SYSTEM_MANAGER, 'Manager', MANAGER_PERMISSIONS, true],
  ['Member', SYSTEM_MEMBER, 'Member', MEMBER_PERMISSIONS, false],
])('%s shell inside a project', (_label, token, myRole, myPermissions, canSettings) => {
  beforeEach(() => {
    api.getProject.mockResolvedValue(fakeProject({ myRole: myRole as 'Manager' | 'Member', myPermissions }))
  })

  it('top bar: toggle, logo, breadcrumb with the project crumb, search, New task, bell, avatar; no theme button, no My tasks link, no Accounts', async () => {
    renderApp('/projects/1/board', token)

    expect(await screen.findByText('board page')).not.toBeNull()
    const crumb = screen.getByRole('navigation', { name: 'Breadcrumb' })
    expect(within(crumb).getByRole('button', { name: 'Project: Website Redesign' })).not.toBeNull()
    expect(crumb.textContent).toBe('/WRWebsite Redesign/Board') // the tile's two letters, then the name
    expect(within(crumb).getByText('Board').getAttribute('aria-current')).toBe('page')
    expect(screen.getByRole('link', { name: 'TaskFlow home' }).getAttribute('href')).toBe('/projects')
    expect(within(screen.getByRole('banner')).queryByRole('link', { name: 'My tasks' })).toBeNull()
    expect(screen.getAllByRole('button', { name: 'Collapse sidebar' }).length).toBeGreaterThan(0)
    expect(screen.getByPlaceholderText('Search or jump to…')).not.toBeNull()
    expect(screen.getByRole('button', { name: /new task/i })).not.toBeNull()
    expect(screen.getByRole('button', { name: /^Notifications/ })).not.toBeNull()
    expect(screen.getByRole('button', { name: /^Account menu/ })).not.toBeNull()
    expect(screen.queryByRole('link', { name: 'Accounts' })).toBeNull()
    expect(screen.queryByRole('button', { name: /switch to (light|dark) mode/i })).toBeNull()
    expect(api.getProject).toHaveBeenCalledWith(1, expect.anything())
    expect(api.getAccounts).not.toHaveBeenCalled()
  })

  it('Search has no key badge but Ctrl/Cmd+K still focuses it; New task is a plus icon and a label with no C badge, and C still opens it', async () => {
    renderApp('/projects/1/board', token)
    await screen.findByText('board page')
    const banner = screen.getByRole('banner')
    const search = screen.getByPlaceholderText('Search or jump to…')
    const newTask = within(banner).getByRole('button', { name: 'New task' })

    expect(banner.textContent).not.toContain('⌘K')
    expect(banner.querySelector('kbd')).toBeNull()
    expect(newTask.querySelector('svg path[d="M5 12h14"]')).not.toBeNull() // Lucide plus
    expect(newTask.textContent).toBe('New task')

    fireEvent.keyDown(document, { key: 'k', ctrlKey: true })
    expect(document.activeElement).toBe(search)
    ;(search as HTMLInputElement).blur()

    fireEvent.keyDown(document, { key: 'c' })
    expect(await screen.findByRole('dialog')).not.toBeNull()
  })

  it('sidebar is always there: the project block, then My tasks and All projects (tile, name, role) and its nav; no brand, no profile block', async () => {
    renderApp('/projects/1/board', token)
    await screen.findByText('board page')

    const sidebar = screen.getAllByRole('complementary')[0]
    const work = within(sidebar).getByRole('navigation', { name: 'Everywhere' })
    expect(Array.from(work.querySelectorAll('a')).map((a) => a.textContent)).toEqual(['My tasks', 'All projects'])
    expect(within(sidebar).getByText('Website Redesign')).not.toBeNull()
    expect(within(sidebar).getByText(myRole as string)).not.toBeNull()
    const nav = within(sidebar).getByRole('navigation', { name: 'Project' })
    expect(Array.from(nav.querySelectorAll('a')).map((a) => a.textContent)).toEqual(canSettings ? PROJECT_NAV : PROJECT_NAV.filter((label) => label !== 'Members'))
    expect(within(sidebar).queryByText('TaskFlow')).toBeNull()
    expect(within(sidebar).queryByRole('link', { name: /profile/i })).toBeNull()
    expect(within(sidebar).queryByRole('button', { name: /log out/i })).toBeNull()
    expect(Boolean(within(sidebar).queryByRole('link', { name: 'Project settings' }))).toBe(canSettings)
    // The top bar's toggle is the only collapse control: the sidebar has no button of its own.
    expect(within(sidebar).queryByRole('button')).toBeNull()
    // Project settings is pinned in its own bottom area; a Member has no such area at all (no empty bar).
    expect(sidebar.querySelector('.mt-auto') !== null).toBe(canSettings)
  })

  it('Members and Project settings are the Manager\'s: links for a Manager, absent for a Member', async () => {
    renderApp('/projects/1/board', token)
    await screen.findByText('board page')
    const sidebar = screen.getAllByRole('complementary')[0]

    if (canSettings) {
      expect(within(sidebar).getByRole('link', { name: 'Members' }).getAttribute('href')).toBe('/projects/1/settings/members')
      expect(within(sidebar).getByRole('link', { name: 'Project settings' }).getAttribute('href')).toBe('/projects/1/settings')
    } else {
      expect(within(sidebar).queryByRole('link', { name: 'Members' })).toBeNull()
      expect(within(sidebar).queryByRole('link', { name: 'Project settings' })).toBeNull()
    }
  })

  it(canSettings ? 'a Manager opens the Members and settings pages' : 'a Member who types the Members or settings URL is sent to the board (no error page)', async () => {
    renderApp('/projects/1/settings/members', token)

    expect(await screen.findByText(canSettings ? 'members page' : 'board page')).not.toBeNull()
    expect(screen.queryByText('not found page')).toBeNull()
  })

  it('Project settings (Manager) has the gear icon, not the sun glyph of the Theme row; same 16px size as the other items', async () => {
    renderApp('/projects/1/board', token)
    await screen.findByText('board page')
    const sidebar = screen.getAllByRole('complementary')[0]
    const link = within(sidebar).queryByRole('link', { name: 'Project settings' })

    if (!canSettings) {
      expect(link).toBeNull()
      return
    }

    const svg = (link as HTMLElement).querySelector('svg') as SVGElement
    expect(svg.getAttribute('width')).toBe('16')
    expect(svg.getAttribute('stroke-width')).toBe('2.4')
    expect(svg.querySelector('path')?.getAttribute('d')).toMatch(/^M12\.22 2h/) // Lucide settings
    expect(svg.querySelector('circle')?.getAttribute('r')).toBe('3')
    expect(svg.querySelectorAll('path')).toHaveLength(1) // the sun glyph is a ring plus eight rays
  })

  it(canSettings ? 'the Overdue item has a line clock icon like the other items' : 'the Overdue item has a line clock icon like the other items (Member)', async () => {
    renderApp('/projects/1/board', token)
    await screen.findByText('board page')
    const sidebar = screen.getAllByRole('complementary')[0]
    const icons = within(sidebar).getByRole('navigation', { name: 'Project' }).querySelectorAll('a > svg')
    const overdue = within(sidebar).getByRole('link', { name: /^Overdue/ })

    expect(overdue.querySelector('svg circle')).not.toBeNull()
    expect(overdue.querySelector('svg polyline')).not.toBeNull()
    expect(overdue.querySelector('.bg-danger')).toBeNull() // no red dot
    for (const icon of Array.from(icons)) {
      expect(icon.getAttribute('width')).toBe('16')
      expect(icon.getAttribute('height')).toBe('16')
    }
  })

  it('the top bar toggle collapses the sidebar to the icon rail (no tile) and back', async () => {
    renderApp('/projects/1/board', token)
    await screen.findByText('board page')
    const sidebar = screen.getAllByRole('complementary')[0]
    const toggle = within(screen.getByRole('banner')).getByRole('button', { name: 'Collapse sidebar' })

    fireEvent.click(toggle)

    expect(within(sidebar).queryByText('Website Redesign')).toBeNull()
    expect(within(sidebar).getByRole('separator')).not.toBeNull()
    expect(sidebar.className).toContain('w-[60px]')

    fireEvent.click(within(screen.getByRole('banner')).getByRole('button', { name: 'Expand sidebar' }))
    expect(sidebar.className).toContain('w-[216px]')
  })

  it('390px drawer: the project tile and nav, then My tasks and All projects (and Project settings for a Manager); Esc closes it', async () => {
    renderApp('/projects/1/board', token)
    await screen.findByText('board page')

    const opener = screen.getByRole('button', { name: 'Open menu' })
    opener.focus()
    fireEvent.click(opener)
    const drawer = screen.getByRole('dialog', { name: 'Primary navigation' })

    const work = within(drawer).getByRole('navigation', { name: 'Everywhere' })
    expect(Array.from(work.querySelectorAll('a')).map((a) => a.textContent)).toEqual(['My tasks', 'All projects'])
    expect(within(drawer).getByText('Website Redesign')).not.toBeNull()
    expect(within(drawer).getByText(myRole as string)).not.toBeNull()
    expect(within(drawer).getByRole('link', { name: 'Board' })).not.toBeNull()
    expect(Boolean(within(drawer).queryByRole('link', { name: 'Project settings' }))).toBe(canSettings)

    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.queryByRole('dialog', { name: 'Primary navigation' })).toBeNull()
    expect(document.activeElement).toBe(opener)
  })

  it('sets the browser tab title to "Page - Project - TaskFlow"', async () => {
    renderApp('/projects/1/board', token)
    await screen.findByText('board page')

    await waitFor(() => expect(document.title).toBe('Board - Website Redesign - TaskFlow'))
  })

  it('Home level with no remembered project: only My tasks and All projects in the sidebar, no project crumb, no New task; the search is there without a Tasks group', async () => {
    renderApp('/my-tasks', token)

    expect(await screen.findByText('my tasks page')).not.toBeNull()
    const sidebar = screen.getAllByRole('complementary')[0]
    expect(Array.from(within(sidebar).getByRole('navigation', { name: 'Everywhere' }).querySelectorAll('a')).map((a) => a.textContent)).toEqual(['My tasks', 'All projects'])
    expect(within(sidebar).queryByRole('navigation', { name: 'Project' })).toBeNull()
    expect(screen.queryByRole('button', { name: /^Project:/ })).toBeNull()
    expect(screen.queryByRole('button', { name: /new task/i })).toBeNull()
    const search = screen.getByPlaceholderText('Search or jump to…')
    fireEvent.change(search, { target: { value: 'my' } })
    expect(screen.queryByRole('group', { name: /^Tasks in/ })).toBeNull()
    expect(within(screen.getByRole('group', { name: 'Pages' })).getByRole('option').textContent).toBe('My tasks')
    expect(screen.getByRole('navigation', { name: 'Breadcrumb' }).textContent).toBe('/My tasks')
    expect(api.getProject).not.toHaveBeenCalled()
    await waitFor(() => expect(document.title).toBe('My tasks - TaskFlow'))
  })

  describe('Home level with a remembered (sticky) project', () => {
    beforeEach(() => {
      setAccessToken(`x.${btoa(JSON.stringify({ nameid: '5' }))}.y`)
      writeLastProjectId(5, 1)
    })

    afterEach(() => setAccessToken(null))

    it('keeps the project block in the sidebar and the search and New task tools, but not the project crumb; breadcrumb TaskFlow / My tasks', async () => {
      renderApp('/my-tasks', token)

      expect(await screen.findByText('my tasks page')).not.toBeNull()
      const sidebar = screen.getAllByRole('complementary')[0]
      expect(await within(sidebar).findByText('Website Redesign')).not.toBeNull()
      expect(Array.from(within(sidebar).getByRole('navigation', { name: 'Project' }).querySelectorAll('a')).map((a) => a.textContent)).toEqual(canSettings ? PROJECT_NAV : PROJECT_NAV.filter((label) => label !== 'Members'))
      expect(screen.getByRole('button', { name: /new task/i })).not.toBeNull()
      expect(screen.getByPlaceholderText('Search or jump to…')).not.toBeNull()
      expect(screen.queryByRole('button', { name: /^Project:/ })).toBeNull()
      expect(screen.getByRole('navigation', { name: 'Breadcrumb' }).textContent).toBe('/My tasks')
      expect(within(sidebar).getByRole('link', { name: 'My tasks' }).getAttribute('aria-current')).toBe('page')
      await waitFor(() => expect(document.title).toBe('My tasks - TaskFlow'))
    })

    it('forgets a remembered project that is no longer mine: only My tasks and All projects', async () => {
      const { ApiError } = await import('../api/client')
      api.getProject.mockRejectedValue(new ApiError(400, { success: false, errorCode: 'Project.Get.NotFound' }, 'gone'))
      renderApp('/projects', token)

      expect(await screen.findByText('projects page')).not.toBeNull()
      await waitFor(() => expect(readLastProjectId(5)).toBeNull())
      expect(within(screen.getAllByRole('complementary')[0]).queryByRole('navigation', { name: 'Project' })).toBeNull()
    })
  })

  it('Home level (Projects): breadcrumb TaskFlow / Projects, All projects current in the sidebar', async () => {
    renderApp('/projects', token)

    expect(await screen.findByText('projects page')).not.toBeNull()
    expect(screen.getByRole('navigation', { name: 'Breadcrumb' }).textContent).toBe('/Projects')
    expect(within(screen.getAllByRole('complementary')[0]).getByRole('link', { name: 'All projects' }).getAttribute('aria-current')).toBe('page')
    await waitFor(() => expect(document.title).toBe('Projects - TaskFlow'))
  })

  it('task detail keeps the project sidebar and shows Project / #id', async () => {
    api.getTask.mockResolvedValue({ id: 12, projectId: 1, title: 'cap-3' })
    renderApp('/tasks/12', token)

    await screen.findByText('task page')
    await screen.findByRole('button', { name: 'Project: Website Redesign' })
    const crumb = screen.getByRole('navigation', { name: 'Breadcrumb' })
    await waitFor(() => expect(crumb.textContent).toBe('/WRWebsite Redesign/Board/#12 cap-3'))
    expect(within(crumb).getByRole('link', { name: 'Board' }).getAttribute('href')).toBe('/projects/1/board')
    const projectNav = within(screen.getAllByRole('complementary')[0]).getByRole('navigation', { name: 'Project' })
    expect(within(projectNav).getByRole('link', { name: 'Board' }).className).toContain('bg-accent-soft')
    expect(screen.getAllByRole('complementary')).not.toHaveLength(0)
  })
})

describe('Landing and Not found (f12 §11)', () => {
  it('"/" lands on the Projects page when there is no remembered project', async () => {
    renderApp('/', SYSTEM_MEMBER)

    expect(await screen.findByText('projects page')).not.toBeNull()
  })

  describe('with a remembered project', () => {
    beforeEach(() => {
      // The session reads the user id from the access token's `nameid` claim.
      setAccessToken(`x.${btoa(JSON.stringify({ nameid: '5' }))}.y`)
    })

    afterEach(() => setAccessToken(null))

    it('"/" lands on the board of the last used project when it is still one of mine', async () => {
      api.getProject.mockResolvedValue(fakeProject())
      writeLastProjectId(5, 1)
      renderApp('/', SYSTEM_MEMBER)

      expect(await screen.findByText('board page')).not.toBeNull()
    })

    it('"/" lands on the Projects page when the remembered project is no longer one of mine', async () => {
      writeLastProjectId(5, 42)
      renderApp('/', SYSTEM_MEMBER)

      expect(await screen.findByText('projects page')).not.toBeNull()
    })
  })

  it('an unknown or forbidden project renders the Not found page and never says the project exists', async () => {
    const { ApiError } = await import('../api/client')
    api.getProject.mockRejectedValue(new ApiError(400, { success: false, errorCode: 'Project.Get.NotFound' }, 'nope'))
    renderApp('/projects/99/board', SYSTEM_MEMBER)

    expect(await screen.findByRole('heading', { name: /page not found/i })).not.toBeNull()
    expect(screen.queryByText('board page')).toBeNull()
    expect(screen.queryByText(/forbidden|permission/i)).toBeNull()
  })

  it('a non-numeric project id renders Not found without asking the server', async () => {
    renderApp('/projects/abc/board', SYSTEM_MEMBER)

    expect(await screen.findByRole('heading', { name: /page not found/i })).not.toBeNull()
    expect(api.getProject).not.toHaveBeenCalled()
  })
})
