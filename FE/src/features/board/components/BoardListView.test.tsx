import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { ApiError } from '../../../api/client'
import { TestProject } from '../../../test/TestProject'

const api = vi.hoisted(() => ({ getTaskPage: vi.fn() }))
vi.mock('../../../api/tasks', () => ({ getTaskPage: api.getTaskPage }))
vi.mock('../../../shared/hooks/useUsersQuery', () => ({ useUsersQuery: () => ({ data: [] }) }))

import { BoardListView } from './BoardListView'

function task(id: number, title: string, status = 'Todo', priority = 'Normal', dueDate: string | null = null) {
  return { id, projectId: 1, title, status, priority, assignee: null, dueDate, isOverdue: false, completedAt: null, version: 'v', allowedTransitions: [] }
}

function page(items: unknown[], pageNumber: number, totalItems: number, pageSize = 50) {
  return { success: true, result: items, pagination: { pageNumber, pageSize, totalPages: Math.ceil(totalItems / pageSize), totalItems, currentCount: items.length } }
}

function renderList(sort: 'priority' | 'dueDate' | 'newest' = 'priority', onSortChange = vi.fn()) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const view = render(
    <QueryClientProvider client={client}>
      <MemoryRouter>
        <TestProject>
          <BoardListView sort={sort} onSortChange={onSortChange} />
        </TestProject>
      </MemoryRouter>
    </QueryClientProvider>,
  )
  return { ...view, onSortChange }
}

const titles = () => screen.getAllByRole('row').slice(1).map((row) => within(row).queryByRole('link')?.textContent)

beforeEach(() => {
  api.getTaskPage.mockResolvedValue(page([task(3, 'Third', 'Done'), task(1, 'First', 'Backlog')], 1, 2))
})

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
})

describe('BoardListView - one flat list, ordered by the server', () => {
  it('asks the project list for page 1 of 50 with the sort and no status, and keeps the server order across statuses', async () => {
    renderList('priority')

    await screen.findByText('Third')
    expect(api.getTaskPage).toHaveBeenCalledWith({ projectId: 1, start: 1, length: 50, sort: 'priority' }, expect.any(AbortSignal))
    expect(api.getTaskPage.mock.calls[0][0]).not.toHaveProperty('status')
    // Done before Backlog: no grouping by status, the rows follow the server.
    expect(titles()).toEqual(['#3Third', '#1First'])
  })

  it.each(['priority', 'dueDate', 'newest'] as const)('sends sort=%s to the server', async (sort) => {
    renderList(sort)

    await screen.findByText('Third')
    expect(api.getTaskPage.mock.calls[0][0].sort).toBe(sort)
  })

  it('shows each row with a status chip, priority and due date', async () => {
    api.getTaskPage.mockResolvedValue(page([task(5, 'Ship it', 'Review', 'Urgent', '2099-01-02')], 1, 1))
    renderList()

    const row = (await screen.findByText('Ship it')).closest('tr')!
    expect(within(row).getByText('Review')).not.toBeNull()
    expect(within(row).getByText('Urgent')).not.toBeNull()
    expect(within(row).getByText('Jan 2')).not.toBeNull()
  })
})

describe('BoardListView - header buttons', () => {
  it('Task, Priority and Due are buttons; Status and Assignee are plain text', async () => {
    renderList()
    await screen.findByText('Third')

    for (const name of ['Task', 'Priority', 'Due']) {
      expect(screen.getByRole('button', { name })).not.toBeNull()
    }
    expect(screen.queryByRole('button', { name: 'Status' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Assignee' })).toBeNull()
    expect(screen.getByRole('columnheader', { name: 'Status' }).hasAttribute('aria-sort')).toBe(false)
    expect(screen.getByRole('columnheader', { name: 'Assignee' }).hasAttribute('aria-sort')).toBe(false)
  })

  it.each([
    ['priority', 'Priority', 'ascending'],
    ['dueDate', 'Due', 'ascending'],
    ['newest', 'Task', 'descending'],
  ] as const)('with sort=%s the %s header is the active one (aria-sort=%s, with an arrow) and the others are not', async (sort, label, direction) => {
    const { container } = renderList(sort)
    await screen.findByText('Third')

    const headers = ['Task', 'Priority', 'Due']
    for (const name of headers) {
      const th = screen.getByRole('button', { name }).closest('th')!
      expect(th.getAttribute('aria-sort')).toBe(name === label ? direction : 'none')
      expect(th.querySelector('svg') !== null).toBe(name === label)
    }
    expect(container.querySelectorAll('th svg')).toHaveLength(1)
  })

  it('clicking a header sets that sort', async () => {
    const { onSortChange } = renderList('priority')
    await screen.findByText('Third')

    fireEvent.click(screen.getByRole('button', { name: 'Due' }))
    fireEvent.click(screen.getByRole('button', { name: 'Task' }))

    expect(onSortChange.mock.calls.map((call) => call[0])).toEqual(['dueDate', 'newest'])
  })
})

describe('BoardListView - show more, empty, error', () => {
  it('shows more: fetches page 2 with the same sort and appends the rows, then the button is gone', async () => {
    api.getTaskPage
      .mockResolvedValueOnce(page([task(1, 'One')], 1, 2, 1))
      .mockResolvedValueOnce(page([task(2, 'Two')], 2, 2, 1))
    renderList('dueDate')

    await screen.findByText('One')
    fireEvent.click(screen.getByRole('button', { name: 'Show more (1 of 2)' }))

    await screen.findByText('Two')
    expect(api.getTaskPage.mock.calls[1][0]).toEqual({ projectId: 1, start: 2, length: 50, sort: 'dueDate' })
    expect(titles()).toEqual(['#1One', '#2Two'])
    expect(screen.queryByRole('button', { name: /Show more/ })).toBeNull()
  })

  it('does not show a Show more button when everything fits one page', async () => {
    renderList()
    await screen.findByText('Third')
    expect(screen.queryByRole('button', { name: /Show more/ })).toBeNull()
  })

  it('says so when the project has no tasks', async () => {
    api.getTaskPage.mockResolvedValue(page([], 1, 0))
    renderList()
    expect(await screen.findByText('No tasks yet.')).not.toBeNull()
  })

  it('shows a loading state, then an error with a retry', async () => {
    api.getTaskPage.mockRejectedValueOnce(new ApiError(500, { success: false, errorCode: 'Task.List.Exception' }, 'boom'))
    renderList()

    expect(screen.getByRole('status').textContent).toBe('Loading…')
    const alert = await screen.findByRole('alert')
    expect(within(alert).queryByText(/Task\.List/)).toBeNull()

    api.getTaskPage.mockResolvedValueOnce(page([task(1, 'Back again')], 1, 1))
    fireEvent.click(within(alert).getByRole('button', { name: 'Try again' }))
    await waitFor(() => expect(screen.getByText('Back again')).not.toBeNull())
  })
})
