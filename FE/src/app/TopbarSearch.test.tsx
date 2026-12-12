import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, useLocation } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { ApiError } from '../api/client'
import { MANAGER_PERMISSIONS, MEMBER_PERMISSIONS } from '../test/projectFixtures'
import { TestProject } from '../test/TestProject'

const api = vi.hoisted(() => ({ searchProjectTasks: vi.fn(), getProjects: vi.fn() }))
vi.mock('../api/tasks', () => ({ searchProjectTasks: api.searchProjectTasks }))
vi.mock('../api/projects', () => ({ getProjects: api.getProjects }))

import { TopbarSearch } from './TopbarSearch'

const PROJECTS = [
  { id: 1, name: 'Website Redesign', description: null, myRole: 'Manager', memberCount: 3, openTaskCount: 2, createdAt: '' },
  { id: 2, name: 'Mobile App', description: null, myRole: 'Member', memberCount: 2, openTaskCount: 0, createdAt: '' },
]

const task = (id: number, title: string, status = 'InProgress') => ({ id, title, status, priority: 'Normal', assignee: null, dueDate: null, isOverdue: false })

function Where() {
  const location = useLocation()
  return <p data-testid="where">{location.pathname}</p>
}

let queryClient: QueryClient

function renderSearch(options: { project?: { myRole: 'Manager' | 'Member'; myPermissions: string[] } | null } = {}) {
  queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const project = options.project === undefined ? { myRole: 'Manager' as const, myPermissions: MANAGER_PERMISSIONS } : options.project
  render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={['/projects/1/board']}>
        {project === null ? <TopbarSearch /> : (
          <TestProject project={project}>
            <TopbarSearch />
          </TestProject>
        )}
        <Where />
      </MemoryRouter>
    </QueryClientProvider>,
  )
  return screen.getByRole('combobox') as HTMLInputElement
}

function type(input: HTMLInputElement, value: string) {
  fireEvent.focus(input)
  fireEvent.change(input, { target: { value } })
}

beforeEach(() => {
  api.getProjects.mockResolvedValue(PROJECTS)
  api.searchProjectTasks.mockResolvedValue([task(11, 'cap-2'), task(12, 'cap-3', 'Review')])
})

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
})

describe('TopbarSearch: groups', () => {
  it('Tasks in <project>: rows with #id, title and status, asked of the server with limit 5 (no project chip)', async () => {
    const input = renderSearch()
    type(input, 'cap')

    const group = await screen.findByRole('group', { name: 'Tasks in Website Redesign' })
    await within(group).findByText('In Progress')
    expect(within(group).getAllByRole('option').map((o) => o.textContent)).toEqual(['#11cap-2In Progress', '#12cap-3Review'])
    expect(api.searchProjectTasks).toHaveBeenCalledWith(1, 'cap', 5, expect.any(AbortSignal))
    expect(within(group).queryByText('Website Redesign')).toBeNull()
    expect(screen.queryByRole('group', { name: 'Projects' })).toBeNull()
  })

  it('Pages for a Manager: the project pages with the project name as a muted suffix, plus My tasks and All projects', async () => {
    const input = renderSearch()
    type(input, 'o')
    const pages = await screen.findByRole('group', { name: 'Pages' })

    expect(within(pages).getAllByRole('option').map((o) => o.textContent)).toEqual([
      'BoardWebsite Redesign',
      'OverdueWebsite Redesign',
      'ReportsWebsite Redesign',
      'Project settingsWebsite Redesign',
      'All projects',
    ])
  })

  it('a query that only matches pages shows just the Pages group (no task call below 2 characters)', async () => {
    const input = renderSearch()
    type(input, 'b')

    const pages = await screen.findByRole('group', { name: 'Pages' })
    expect(within(pages).getAllByRole('option')[0].textContent).toBe('BoardWebsite Redesign')
    expect(screen.queryByRole('group', { name: /^Tasks in/ })).toBeNull()
    await act(async () => {
      await new Promise((r) => setTimeout(r, 350))
    })
    expect(api.searchProjectTasks).not.toHaveBeenCalled()
  })

  it('Members and Project settings are not offered to a Member', async () => {
    const input = renderSearch({ project: { myRole: 'Member', myPermissions: MEMBER_PERMISSIONS } })
    type(input, 'e')
    const pages = await screen.findByRole('group', { name: 'Pages' })
    const labels = within(pages).getAllByRole('option').map((o) => o.textContent)

    expect(labels).toContain('Team capacityWebsite Redesign')
    expect(labels.some((l) => l?.startsWith('Members'))).toBe(false)
    expect(labels.some((l) => l?.startsWith('Project settings'))).toBe(false)
  })

  it('Projects group from the cached list, with a Switch project hint and the role chip; picking opens its Board', async () => {
    const input = renderSearch()
    type(input, 'mobile')

    const group = await screen.findByRole('group', { name: 'Projects' })
    expect(within(group).getByRole('option').textContent).toBe('Mobile AppSwitch projectMember')

    fireEvent.click(within(group).getByRole('option'))
    expect(screen.getByTestId('where').textContent).toBe('/projects/2/board')
    expect(input.value).toBe('')
  })

  it('matching letters are bold', async () => {
    const input = renderSearch()
    type(input, 'cap')
    const group = await screen.findByRole('group', { name: 'Tasks in Website Redesign' })
    await within(group).findByText('In Progress')

    expect(Array.from(group.querySelectorAll('strong')).map((b) => b.textContent)).toEqual(['cap', 'cap'])
  })
})

describe('TopbarSearch: no current project', () => {
  it('hides the Tasks group and never asks the server; pages and projects still work', async () => {
    const input = renderSearch({ project: null })
    type(input, 'pro')

    const pages = await screen.findByRole('group', { name: 'Pages' })
    expect(within(pages).getAllByRole('option').map((o) => o.textContent)).toEqual(['All projects'])
    expect(screen.queryByRole('group', { name: /^Tasks in/ })).toBeNull()
    await act(async () => {
      await new Promise((r) => setTimeout(r, 350))
    })
    expect(api.searchProjectTasks).not.toHaveBeenCalled()
  })
})

describe('TopbarSearch: requests', () => {
  it('is debounced: fast typing sends one request for the final term, and not before 250 ms', async () => {
    const input = renderSearch()
    type(input, 'ca')
    type(input, 'cap')
    await act(async () => {
      await new Promise((r) => setTimeout(r, 120))
    })
    expect(api.searchProjectTasks).not.toHaveBeenCalled()

    await waitFor(() => expect(api.searchProjectTasks).toHaveBeenCalledTimes(1))
    expect(api.searchProjectTasks.mock.calls[0][1]).toBe('cap')
  })

  it('cancels the in-flight request when the term changes', async () => {
    const signals: AbortSignal[] = []
    api.searchProjectTasks.mockImplementation((_p: number, _q: string, _l: number, signal: AbortSignal) => {
      signals.push(signal)
      return new Promise(() => {})
    })
    const input = renderSearch()
    type(input, 'cap')
    await waitFor(() => expect(signals).toHaveLength(1))
    expect(signals[0].aborted).toBe(false)

    type(input, 'capa')
    await waitFor(() => expect(signals[0].aborted).toBe(true))
  })

  it('shows Searching while the answer is on its way, and No results when nothing matches anywhere', async () => {
    let resolve: (value: unknown[]) => void = () => {}
    api.searchProjectTasks.mockReturnValue(new Promise((r) => (resolve = r)))
    const input = renderSearch()
    type(input, 'zzz')

    expect(await screen.findByText('Searching tasks…')).not.toBeNull()
    expect(screen.queryByText('No results')).toBeNull()

    await act(async () => resolve([]))
    expect(await screen.findByText('No results')).not.toBeNull()
  })

  it('a failed search says so in the Tasks group, never a raw code, and keeps pages', async () => {
    api.searchProjectTasks.mockRejectedValue(new ApiError(403, { success: false, errorCode: 'Project.Access.Forbidden' }, 'forbidden'))
    const input = renderSearch()
    type(input, 'boa')

    expect(await screen.findByText('Tasks could not be searched. Try again.')).not.toBeNull()
    expect(screen.queryByText(/Project\.Access/)).toBeNull()
    expect(screen.getByRole('group', { name: 'Pages' })).not.toBeNull()
  })

  it('NotFound reads as No results and refreshes the projects list', async () => {
    api.searchProjectTasks.mockRejectedValue(new ApiError(400, { success: false, errorCode: 'Project.Get.NotFound' }, 'gone'))
    const input = renderSearch()
    await waitFor(() => expect(api.getProjects).toHaveBeenCalledTimes(1))
    type(input, 'zzz')

    expect(await screen.findByText('No results')).not.toBeNull()
    expect(screen.queryByText(/could not be searched/)).toBeNull()
    await waitFor(() => expect(api.getProjects).toHaveBeenCalledTimes(2))
  })
})

describe('TopbarSearch: keyboard and roles', () => {
  it('is a combobox with a listbox; the first row is highlighted by default and aria-activedescendant follows', async () => {
    const input = renderSearch()
    expect(input.getAttribute('aria-expanded')).toBe('false')
    type(input, 'cap')
    const group = await screen.findByRole('group', { name: 'Tasks in Website Redesign' })
    await within(group).findByText('In Progress')

    const options = screen.getAllByRole('option')
    expect(input.getAttribute('aria-expanded')).toBe('true')
    expect(screen.getByRole('listbox')).not.toBeNull()
    expect(options[0].getAttribute('aria-selected')).toBe('true')
    expect(input.getAttribute('aria-activedescendant')).toBe(options[0].id)
  })

  it('ArrowDown and ArrowUp move across groups and wrap; Enter opens the highlighted row', async () => {
    api.searchProjectTasks.mockResolvedValue([])
    const input = renderSearch()
    type(input, 'e')
    await screen.findByRole('group', { name: 'Pages' })
    await screen.findByRole('group', { name: 'Projects' })
    const count = screen.getAllByRole('option').length

    fireEvent.keyDown(input, { key: 'ArrowDown' })
    expect(input.getAttribute('aria-activedescendant')).toBe(screen.getAllByRole('option')[1].id)
    fireEvent.keyDown(input, { key: 'ArrowUp' })
    fireEvent.keyDown(input, { key: 'ArrowUp' })
    expect(input.getAttribute('aria-activedescendant')).toBe(screen.getAllByRole('option')[count - 1].id)

    fireEvent.keyDown(input, { key: 'ArrowDown' })
    fireEvent.keyDown(input, { key: 'Enter' })
    expect(screen.getByTestId('where').textContent).toBe('/projects/1/overdue') // wrapped back to the first row
  })

  it('Enter on a task opens it', async () => {
    const input = renderSearch()
    type(input, 'cap')
    await screen.findByText('In Progress')

    fireEvent.keyDown(input, { key: 'Enter' })
    expect(screen.getByTestId('where').textContent).toBe('/tasks/11')
  })

  it('Esc clears and closes and keeps focus; a second Esc leaves the box; Tab closes', async () => {
    const input = renderSearch()
    input.focus()
    type(input, 'bo')
    await screen.findByRole('listbox')

    fireEvent.keyDown(input, { key: 'Escape' })
    expect(input.value).toBe('')
    expect(screen.queryByRole('listbox')).toBeNull()
    expect(document.activeElement).toBe(input)

    fireEvent.keyDown(input, { key: 'Escape' })
    expect(document.activeElement).not.toBe(input)

    type(input, 'bo')
    await screen.findByRole('listbox')
    fireEvent.keyDown(input, { key: 'Tab' })
    expect(screen.queryByRole('listbox')).toBeNull()
  })

  it('Ctrl/Cmd+K focuses the box, and the placeholder stays', () => {
    const input = renderSearch()
    expect(input.placeholder).toBe('Search or jump to…')
    fireEvent.keyDown(document, { key: 'k', metaKey: true })
    expect(document.activeElement).toBe(input)
  })

  it('the Esc that closes the list never reaches a layer behind it', async () => {
    const input = renderSearch()
    const behind = vi.fn()
    document.addEventListener('keydown', behind)
    type(input, 'bo')
    await screen.findByRole('listbox')

    fireEvent.keyDown(input, { key: 'Escape' })

    document.removeEventListener('keydown', behind)
    expect(behind).not.toHaveBeenCalled()
  })
})
