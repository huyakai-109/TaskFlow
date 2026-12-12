import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, useLocation } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { TestProject } from '../../test/TestProject'

const api = vi.hoisted(() => ({ getBoard: vi.fn(), getTaskPage: vi.fn(), getOverdueTasks: vi.fn() }))
vi.mock('../../api/tasks', () => ({ getBoard: api.getBoard, getTaskPage: api.getTaskPage, getOverdueTasks: api.getOverdueTasks }))
vi.mock('../../shared/hooks/useUsersQuery', () => ({ useUsersQuery: () => ({ data: [] }) }))
vi.mock('../../shared/lib/presenceConnection', () => ({ joinScope: vi.fn(), getScopeViewers: () => 'unknown', subscribeJoinRefused: () => () => {} }))

import { BoardPage } from './BoardPage'

const STATUSES = ['Backlog', 'Todo', 'InProgress', 'Review', 'Done']
const oneTask = { id: 1, projectId: 1, title: 'Only task', status: 'Backlog', priority: 'Normal', assignee: null, dueDate: null, isOverdue: false, completedAt: null, version: 'v', allowedTransitions: [] }

function Where() {
  const location = useLocation()
  return <p data-testid="where">{location.pathname + location.search}</p>
}

function renderBoard(url = '/projects/1/board') {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[url]}>
        <TestProject>
          <BoardPage />
        </TestProject>
        <Where />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

beforeEach(() => {
  window.localStorage.clear()
  api.getBoard.mockResolvedValue({
    columns: STATUSES.map((status) => ({ status, items: status === 'Backlog' ? [oneTask] : [], pagination: { pageNumber: 1, pageSize: 50, totalPages: 1, totalItems: status === 'Backlog' ? 1 : 0, currentCount: status === 'Backlog' ? 1 : 0 } })),
  })
  api.getTaskPage.mockResolvedValue({ success: true, result: [oneTask], pagination: { pageNumber: 1, pageSize: 50, totalPages: 1, totalItems: 1, currentCount: 1 } })
  api.getOverdueTasks.mockResolvedValue({ success: true, result: [], pagination: { totalItems: 0 } })
})

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
})

describe('Board page - Sort in Board and List', () => {
  it('the sort stays in the URL when switching Board -> List -> Board, and the list asks the server for it', async () => {
    renderBoard('/projects/1/board?sort=dueDate')
    await screen.findByText('Only task')

    fireEvent.click(screen.getByRole('tab', { name: 'List' }))
    await waitFor(() => expect(api.getTaskPage).toHaveBeenCalledWith(expect.objectContaining({ projectId: 1, start: 1, length: 50, sort: 'dueDate' }), expect.anything()))
    expect(screen.getByTestId('where').textContent).toBe('/projects/1/board?sort=dueDate')

    fireEvent.click(screen.getByRole('tab', { name: 'Board' }))
    expect(screen.getByTestId('where').textContent).toBe('/projects/1/board?sort=dueDate')
    expect(screen.getByRole('button', { name: /Sort:/ }).textContent).toContain('Due date')
  })

  it('a List header sets ?sort= and the list is refetched under the new sort; the Sort menu shows it', async () => {
    renderBoard()
    fireEvent.click(await screen.findByRole('tab', { name: 'List' }))
    const table = await screen.findByRole('table')

    fireEvent.click(within(table).getByRole('button', { name: 'Due' }))

    await waitFor(() => expect(screen.getByTestId('where').textContent).toBe('/projects/1/board?sort=dueDate'))
    await waitFor(() => expect(api.getTaskPage).toHaveBeenCalledWith(expect.objectContaining({ sort: 'dueDate' }), expect.anything()))
    expect(screen.getByRole('button', { name: /Sort:/ }).textContent).toContain('Due date')
    const fresh = await screen.findByRole('table') // the list reloads under the new sort
    expect(within(fresh).getByRole('button', { name: 'Due' }).closest('th')!.getAttribute('aria-sort')).toBe('ascending')
  })

  it('the Sort menu and the headers set the same thing; Priority (the default) removes the parameter', async () => {
    renderBoard('/projects/1/board?sort=newest')
    fireEvent.click(await screen.findByRole('tab', { name: 'List' }))
    const table = await screen.findByRole('table')

    fireEvent.click(within(table).getByRole('button', { name: 'Priority' }))
    await waitFor(() => expect(screen.getByTestId('where').textContent).toBe('/projects/1/board'))
  })

  it('says what Sort covers: all tasks in List, each column in Board (Done by completion date in the tooltip)', async () => {
    renderBoard()
    const boardHelp = await screen.findByText('Sorts within each column')
    expect(boardHelp.getAttribute('title')).toContain('Done is always ordered by completion date')

    fireEvent.click(screen.getByRole('tab', { name: 'List' }))
    expect(screen.getByText('Sorts all tasks')).not.toBeNull()
    expect(screen.queryByText('Sorts within each column')).toBeNull()
  })
})
