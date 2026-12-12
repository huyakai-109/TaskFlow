import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { clearSession, setSession } from '../shared/lib/authSession'
import { TestProject } from '../test/TestProject'

const { getProjects } = vi.hoisted(() => ({ getProjects: vi.fn() }))
vi.mock('../api/projects', () => ({ getProjects, createProject: vi.fn() }))

import { ProjectSwitcher } from './ProjectSwitcher'

const PROJECTS = [
  { id: 1, name: 'Website Redesign', description: null, myRole: 'Manager', memberCount: 3, openTaskCount: 2, createdAt: '' },
  { id: 2, name: 'Mobile App', description: null, myRole: 'Member', memberCount: 2, openTaskCount: 0, createdAt: '' },
]

function renderSwitcher(permissions: string[]) {
  act(() => setSession(permissions))
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={['/projects/1/board']}>
        <Routes>
          <Route
            path="*"
            element={
              <TestProject>
                <ProjectSwitcher />
              </TestProject>
            }
          />
        </Routes>
        <Routes>
          <Route path="/projects" element={<p>projects page</p>} />
          <Route path="/projects/2/board" element={<p>mobile board</p>} />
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

/** In the app the project list is already cached by the layout when the menu opens; let the query settle first. */
async function openMenu() {
  await act(async () => {
    await new Promise((resolve) => setTimeout(resolve, 20))
  })
  fireEvent.click(screen.getByRole('button', { name: /Website Redesign/ }))
  await screen.findByRole('menuitem', { name: /Mobile App/ })
  return screen.getAllByRole('menuitem')
}

describe('ProjectSwitcher (approved mock sections 1 and 10)', () => {
  it('is the project crumb: shows the current project name (and no repeated role line) when closed', async () => {
    renderSwitcher(['ViewTasks'])

    const button = screen.getByRole('button', { name: 'Project: Website Redesign' })
    expect(button.textContent).toContain('Website Redesign')
    expect(button.textContent).not.toContain('You are')
    expect(button.getAttribute('aria-haspopup')).toBe('menu')
    expect(button.getAttribute('aria-expanded')).toBe('false')
  })

  it('opens on click and lists only my projects (tile, name, role chip), focusing the current one', async () => {
    renderSwitcher(['ViewTasks'])
    const items = await openMenu()

    expect(items.map((item) => item.textContent)).toEqual(['WRWebsite RedesignManager', 'MAMobile AppMember'])
    expect(items[0].getAttribute('aria-current')).toBe('true')
    expect(items[1].getAttribute('aria-current')).toBeNull()
    expect(document.activeElement).toBe(items[0])
  })

  it('has no All projects row and no New project row, even with the system CreateProjects permission', async () => {
    renderSwitcher(['CreateProjects'])
    const items = await openMenu()

    expect(items).toHaveLength(2)
    expect(screen.queryByRole('menuitem', { name: /All projects/ })).toBeNull()
    expect(screen.queryByRole('menuitem', { name: /New project/ })).toBeNull()
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('keeps a long list scrollable and every project reachable from the keyboard', async () => {
    getProjects.mockResolvedValue(Array.from({ length: 12 }, (_, i) => ({ id: i + 1, name: `Project ${i + 1}`, description: null, myRole: 'Member', memberCount: 1, openTaskCount: 0, createdAt: '' })))
    renderSwitcher(['ViewTasks'])
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 20))
    })
    fireEvent.click(screen.getByRole('button', { name: /Website Redesign/ }))
    const items = await screen.findAllByRole('menuitem')

    expect(items).toHaveLength(12)
    expect(items[0].parentElement?.className).toContain('overflow-y-auto')
    expect(items[0].parentElement?.className).toContain('max-h-')
    fireEvent.keyDown(screen.getByRole('menu'), { key: 'End' })
    expect(document.activeElement).toBe(items[11])
  })

  it('arrow keys move, Home/End jump, wrapping at the ends', async () => {
    renderSwitcher(['ViewTasks'])
    const items = await openMenu()
    const menu = screen.getByRole('menu')

    fireEvent.keyDown(menu, { key: 'ArrowDown' })
    expect(document.activeElement).toBe(items[1])
    fireEvent.keyDown(menu, { key: 'End' })
    expect(document.activeElement).toBe(items[items.length - 1])
    fireEvent.keyDown(menu, { key: 'ArrowDown' })
    expect(document.activeElement).toBe(items[0])
    fireEvent.keyDown(menu, { key: 'ArrowUp' })
    expect(document.activeElement).toBe(items[items.length - 1])
    fireEvent.keyDown(menu, { key: 'Home' })
    expect(document.activeElement).toBe(items[0])
  })

  it('Esc closes the menu and returns focus to the button', async () => {
    renderSwitcher(['ViewTasks'])
    const button = screen.getByRole('button', { name: /Website Redesign/ })
    button.focus()
    fireEvent.click(button)
    await screen.findAllByRole('menuitem')

    fireEvent.keyDown(screen.getByRole('menu'), { key: 'Escape' })

    expect(screen.queryByRole('menu')).toBeNull()
    expect(document.activeElement).toBe(button)
  })

  it('picking a project opens its board', async () => {
    renderSwitcher(['ViewTasks'])
    fireEvent.click((await openMenu()).find((item) => item.textContent?.includes('Mobile App')) as HTMLElement)

    expect(await screen.findByText('mobile board')).not.toBeNull()
  })
})

describe('ProjectSwitcher — focus when opened before the list has loaded (bug fix)', () => {
  it('shows Loading while the list is on its way, then moves focus to the current project', async () => {
    let resolve: (value: typeof PROJECTS) => void = () => {}
    getProjects.mockReturnValue(new Promise((r) => (resolve = r)))
    renderSwitcher(['ViewTasks'])

    fireEvent.click(screen.getByRole('button', { name: /Website Redesign/ }))
    expect(screen.queryAllByRole('menuitem')).toHaveLength(0)
    expect(screen.getByText('Loading projects…')).not.toBeNull()

    await act(async () => resolve(PROJECTS))

    const current = await screen.findByRole('menuitem', { name: /Website Redesign/ })
    expect(document.activeElement).toBe(current)
  })

  it('does not steal focus once the user has moved within the menu', async () => {
    renderSwitcher(['ViewTasks'])
    const items = await openMenu()
    fireEvent.keyDown(screen.getByRole('menu'), { key: 'ArrowDown' })
    expect(document.activeElement).toBe(items[1])

    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 20))
    })

    expect(document.activeElement).toBe(items[1])
  })
})

describe('ProjectSwitcher: Esc closes only the topmost layer', () => {
  it('the Esc that closes the menu never reaches a layer behind it (a drawer or dialog listens on the document)', async () => {
    renderSwitcher(['ViewTasks'])
    const behind = vi.fn()
    document.addEventListener('keydown', behind)
    fireEvent.click(screen.getByRole('button', { name: /Website Redesign/ }))
    await screen.findAllByRole('menuitem')

    fireEvent.keyDown(screen.getByRole('menu'), { key: 'Escape' })

    document.removeEventListener('keydown', behind)
    expect(screen.queryByRole('menu')).toBeNull()
    expect(behind).not.toHaveBeenCalled()
  })
})
