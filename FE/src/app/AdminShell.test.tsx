import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, cleanup, render, screen } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { clearSession, setSession } from '../shared/lib/authSession'

const api = vi.hoisted(() => ({
  getBoard: vi.fn(),
  getTaskPage: vi.fn(),
  getOverdueTasks: vi.fn(),
  getUsers: vi.fn(),
  getAccounts: vi.fn(),
  getNotifications: vi.fn(),
  getWorkflow: vi.fn(),
  joinScope: vi.fn(),
}))

vi.mock('../api/tasks', () => ({ getBoard: api.getBoard, getTaskPage: api.getTaskPage, getOverdueTasks: api.getOverdueTasks }))
vi.mock('../api/users', () => ({ getUsers: api.getUsers, getAccounts: api.getAccounts }))
vi.mock('../api/notifications', () => ({ getNotifications: api.getNotifications }))
vi.mock('../api/workflow', () => ({ getWorkflow: api.getWorkflow }))
vi.mock('../shared/lib/presenceConnection', () => ({ joinScope: api.joinScope, getScopeViewers: () => 'unknown' }))
vi.mock('../features/accounts/AccountsPage', () => ({ AccountsPage: () => <p>accounts page</p> }))

import { AppLayout } from './AppLayout'
import { HomeRedirect } from './HomeRedirect'
import { RequirePermission } from './RequirePermission'
import { RequireTaskAccess } from './RequireTaskAccess'

const ADMIN = ['ManageUsers']
const MANAGER = ['ViewTasks', 'CreateTasks', 'UpdateTasks', 'MoveTasks', 'AssignTasks', 'PlanTasks', 'AssignAnyone', 'ViewReports']
const MEMBER = ['ViewTasks', 'CreateTasks', 'UpdateTasks', 'MoveTasks', 'AssignTasks']

const EMPTY_BOARD = { columns: [] }
const EMPTY_PAGE = { success: true, result: [], pagination: { totalItems: 0 } }

beforeEach(() => {
  // jsdom has no matchMedia (ThemeToggle, useSidebarCollapse).
  vi.stubGlobal('matchMedia', (query: string) => ({ matches: false, media: query, addEventListener: vi.fn(), removeEventListener: vi.fn(), addListener: vi.fn(), removeListener: vi.fn() }))
  api.getBoard.mockResolvedValue(EMPTY_BOARD)
  api.getTaskPage.mockResolvedValue(EMPTY_PAGE)
  api.getOverdueTasks.mockResolvedValue(EMPTY_PAGE)
  api.getUsers.mockResolvedValue([])
  api.getAccounts.mockResolvedValue([])
  api.getNotifications.mockResolvedValue(EMPTY_PAGE)
  api.getWorkflow.mockResolvedValue({})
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
              <Route path="board" element={<p>board page</p>} />
              <Route path="my-tasks" element={<p>my tasks page</p>} />
              <Route path="overdue" element={<p>overdue page</p>} />
              <Route path="team-capacity" element={<p>capacity page</p>} />
              <Route path="reports" element={<p>reports page</p>} />
              <Route path="tasks/:id" element={<p>task page</p>} />
            </Route>
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

const TASK_NAV = ['My tasks', 'Board', 'Reports', 'Team capacity', 'Overdue']

describe('Admin shell (session with ManageUsers and no ViewTasks)', () => {
  it('lands on /accounts from "/" instead of /board', async () => {
    renderApp('/', ADMIN)

    expect(await screen.findByText('accounts page')).not.toBeNull()
    expect(screen.queryByText('board page')).toBeNull()
  })

  it('shows only the Accounts nav item: no task nav, no Views block', () => {
    renderApp('/accounts', ADMIN)

    const nav = screen.getAllByRole('navigation', { name: 'Primary' })[0]
    expect(Array.from(nav.querySelectorAll('a')).map((a) => a.textContent)).toEqual(['Accounts'])
    for (const label of TASK_NAV) {
      expect(screen.queryByRole('link', { name: label })).toBeNull()
    }
    expect(screen.queryByText('Views')).toBeNull()
  })

  it('has no search, New task or notification bell in the top bar, and keeps the theme toggle and menu', () => {
    renderApp('/accounts', ADMIN)

    expect(screen.queryByLabelText('Search or jump to…')).toBeNull()
    expect(screen.queryByPlaceholderText('Search or jump to…')).toBeNull()
    expect(screen.queryByRole('button', { name: /new task/i })).toBeNull()
    expect(screen.queryByRole('button', { name: /^Notifications/ })).toBeNull()
    expect(screen.getByRole('button', { name: /switch to (light|dark) mode/i })).not.toBeNull()
  })

  it.each(['/board', '/my-tasks', '/tasks/12', '/reports', '/team-capacity', '/overdue'])('redirects %s to /accounts', async (path) => {
    renderApp(path, ADMIN)

    expect(await screen.findByText('accounts page')).not.toBeNull()
  })

  it('fires no task endpoint, notification poll, task-side roster, workflow call or presence Join; only the Admin account list may load', async () => {
    renderApp('/board', ADMIN)
    await screen.findByText('accounts page')
    await act(async () => {
      await Promise.resolve()
    })

    expect(api.getBoard).not.toHaveBeenCalled()
    expect(api.getTaskPage).not.toHaveBeenCalled()
    expect(api.getOverdueTasks).not.toHaveBeenCalled()
    expect(api.getNotifications).not.toHaveBeenCalled()
    expect(api.getUsers).not.toHaveBeenCalled()
    expect(api.getWorkflow).not.toHaveBeenCalled()
    expect(api.joinScope).not.toHaveBeenCalled()
    expect(api.getAccounts).toHaveBeenCalled()
  })
})

describe.each([
  ['Manager', MANAGER],
  ['Member', MEMBER],
])('%s shell is unchanged', (_role, permissions) => {
  it('lands on /board and shows the task nav, Views, search, New task and the bell, but no Accounts', async () => {
    renderApp('/', permissions)

    expect(await screen.findByText('board page')).not.toBeNull()
    for (const label of TASK_NAV) {
      expect(screen.getAllByRole('link', { name: new RegExp(label) }).length).toBeGreaterThan(0)
    }
    expect(screen.getByText('Views')).not.toBeNull()
    expect(screen.queryByRole('link', { name: 'Accounts' })).toBeNull()
    expect(screen.getByPlaceholderText('Search or jump to…')).not.toBeNull()
    expect(screen.getByRole('button', { name: /new task/i })).not.toBeNull()
    expect(screen.getByRole('button', { name: /^Notifications/ })).not.toBeNull()
    // Proves the spies are wired: the same shell does call the task endpoints for these roles.
    expect(api.getBoard).toHaveBeenCalled()
    expect(api.getUsers).toHaveBeenCalled()
    expect(api.getAccounts).not.toHaveBeenCalled()
  })

  it('keeps task routes reachable', async () => {
    renderApp('/my-tasks', permissions)

    expect(await screen.findByText('my tasks page')).not.toBeNull()
  })
})
