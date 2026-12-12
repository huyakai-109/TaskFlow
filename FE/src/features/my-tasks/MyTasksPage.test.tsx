import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import type { Board, TaskSummary } from '../../api/types'

import { MyTasksPage } from './MyTasksPage'

const {
  useBoardQuery,
  useProjectsQuery,
  useUsersQuery,
  useAuthSession,
  useMoveTaskMutation,
  useReviewQueueListQuery,
  useMyReviewsQuery,
  useTakeReviewMutation,
  useFinishReviewMutation,
  useStepOffReviewMutation,
} = vi.hoisted(() => ({
  useBoardQuery: vi.fn(),
  useProjectsQuery: vi.fn(),
  useUsersQuery: vi.fn(),
  useAuthSession: vi.fn(),
  useMoveTaskMutation: vi.fn(),
  useReviewQueueListQuery: vi.fn(),
  useMyReviewsQuery: vi.fn(),
  useTakeReviewMutation: vi.fn(),
  useFinishReviewMutation: vi.fn(),
  useStepOffReviewMutation: vi.fn(),
}))

// f12: My tasks reads `GET tasks?assigneeId=me&status=` (`useMyTasksQuery`) instead of one project's
// board. These tests keep their board-shaped fixtures; this shim answers each status query from them,
// keeping only the rows assigned to the signed-in user, as the server filter does.
vi.mock('./hooks/useMyTasksQuery', () => ({
  useMyTasksQuery: (status: string, userId: number | null, projectId: number | null = null) => {
    const board = useBoardQuery()
    const column = board.data?.columns.find((c: { status: string }) => c.status === status)
    const items = (column?.items ?? []).filter((item: TaskSummary) => item.assignee?.id === userId && (projectId === null || item.projectId === projectId))
    return {
      isPending: board.isPending === true,
      isError: board.isError === true,
      error: board.error,
      refetch: vi.fn(),
      data: board.isPending === true ? undefined : { result: items, pagination: null },
    }
  },
}))
vi.mock('../../shared/hooks/useUsersQuery', () => ({ useUsersQuery }))
vi.mock('../../shared/hooks/useProjectsQuery', () => ({ useProjectsQuery }))
vi.mock('../../shared/hooks/useAuthSession', () => ({ useAuthSession }))
vi.mock('../../shared/hooks/useMoveTaskMutation', () => ({ useMoveTaskMutation }))
vi.mock('../../shared/hooks/useReviewQueueQuery', () => ({ useReviewQueueListQuery }))
vi.mock('./hooks/useMyReviewsQuery', () => ({ useMyReviewsQuery }))
vi.mock('../../shared/hooks/useTakeReviewMutation', () => ({ useTakeReviewMutation }))
vi.mock('../../shared/hooks/useFinishReviewMutation', () => ({ useFinishReviewMutation }))
vi.mock('../../shared/hooks/useStepOffReviewMutation', () => ({ useStepOffReviewMutation }))

function inProgressTask(id: number): TaskSummary {
  return {
    id,
    projectId: 1,
    projectName: 'Website Redesign',
    title: `Task ${id}`,
    status: 'InProgress',
    priority: 'Normal',
    assignee: { id: 1, userName: 'member1' },
    dueDate: null,
    isOverdue: false,
    completedAt: null,
    version: 'v1',
    allowedTransitions: [{ status: 'Review', operation: 'Move', requiresReason: false, requiresTakeover: false }],
    canTakeOver: false,
    canAssignOthers: false,
    reviewer: null,
    reviewCompletedAt: null,
    canTakeReview: false,
    canFinishReview: false,
    canStepOffReview: false,
  }
}

function reviewTask(id: number, overrides: Partial<TaskSummary> = {}): TaskSummary {
  return {
    id,
    projectId: 1,
    projectName: 'Website Redesign',
    title: `Review ${id}`,
    status: 'Review',
    priority: 'Normal',
    assignee: { id: 2, userName: 'member2' },
    dueDate: null,
    isOverdue: false,
    completedAt: null,
    version: 'v1',
    allowedTransitions: [
      { status: 'Done', operation: 'Move', requiresReason: false, requiresTakeover: false },
      { status: 'InProgress', operation: 'Move', requiresReason: false, requiresTakeover: false },
    ],
    canTakeOver: false,
    canAssignOthers: false,
    reviewer: null,
    reviewCompletedAt: null,
    canTakeReview: true,
    canFinishReview: false,
    canStepOffReview: false,
    ...overrides,
  }
}

function boardWithReview(items: TaskSummary[]): Board {
  return {
    columns: [
      { status: 'Backlog', items: [], pagination: null },
      { status: 'Todo', items: [], pagination: null },
      { status: 'InProgress', items: [], pagination: null },
      { status: 'Review', items, pagination: null },
      { status: 'Done', items: [], pagination: null },
    ],
  }
}

function emptyBoard(items: TaskSummary[]): Board {
  return {
    columns: [
      { status: 'Backlog', items: [], pagination: null },
      { status: 'Todo', items: [], pagination: null },
      { status: 'InProgress', items, pagination: null },
      { status: 'Review', items: [], pagination: null },
      { status: 'Done', items: [], pagination: null },
    ],
  }
}

beforeEach(() => {
  // f12 shell: the Home tab's project filter chips read my project list.
  useProjectsQuery.mockReturnValue({ data: [] })
})

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
})

/**
 * Bug fix (2026-11-22): the first "In progress" row's "Submit for review"
 * used to render filled/primary (the `primary={index === 0}` flag on
 * `TaskRow`) while the identical-label rows below it stayed secondary. The
 * flag is gone — every row sharing a label must render with the same classes.
 */
describe('MyTasksPage — row actions sharing a label render identically (no first-row emphasis)', () => {
  it('renders every "Submit for review" button with the same (secondary) classes', () => {
    useAuthSession.mockReturnValue({ userId: 1 })
    useUsersQuery.mockReturnValue({ data: [{ id: 1, userName: 'member1', displayName: 'Member One', role: 'Member', avatarUrl: null, isActive: true }] })
    useMoveTaskMutation.mockReturnValue({ mutate: vi.fn() })
    useTakeReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useFinishReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useStepOffReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useReviewQueueListQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })
    useMyReviewsQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })
    useBoardQuery.mockReturnValue({
      isPending: false,
      isError: false,
      isSuccess: true,
      data: emptyBoard([inProgressTask(1), inProgressTask(2), inProgressTask(3)]),
    })

    render(
      <MemoryRouter>
        <MyTasksPage />
      </MemoryRouter>,
    )

    const buttons = screen.getAllByRole('button', { name: 'Submit for review' })
    expect(buttons).toHaveLength(3)

    const classNames = buttons.map((button) => button.className)
    expect(new Set(classNames).size).toBe(1)
    // Secondary, not the filled/primary accent look the first row used to get.
    for (const className of classNames) {
      expect(className).not.toContain('bg-accent ')
      expect(className).toContain('border-border')
    }
  })
})

/**
 * Approved mock (`docs/design/mocks/f11-ui-mock.html`) bug fix — the row's
 * actions must be a grid sibling of the title/meta block, never nested
 * inside the same element or line (that was the "title squeezed to one
 * letter, buttons overlapping it" bug this pass fixes).
 */
describe('MyTasksPage — row structure: actions are a sibling of the title block, not nested in it', () => {
  it('renders the title link and the action button as siblings inside the row', () => {
    useAuthSession.mockReturnValue({ userId: 1 })
    useUsersQuery.mockReturnValue({ data: [{ id: 1, userName: 'member1', displayName: 'Member One', role: 'Member', avatarUrl: null, isActive: true }] })
    useMoveTaskMutation.mockReturnValue({ mutate: vi.fn() })
    useTakeReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useFinishReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useStepOffReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useReviewQueueListQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })
    useMyReviewsQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })
    useBoardQuery.mockReturnValue({ isPending: false, isError: false, isSuccess: true, data: emptyBoard([inProgressTask(1)]) })

    render(
      <MemoryRouter>
        <MyTasksPage />
      </MemoryRouter>,
    )

    const titleLink = screen.getByRole('link', { name: /Task 1/ })
    const actionButton = screen.getByRole('button', { name: 'Submit for review' })
    const row = actionButton.closest('.grid') as HTMLElement
    expect(row).not.toBeNull()

    // The actions cell is its own direct child of the row grid, a sibling
    // of the title's cell — not an ancestor/descendant of it, and not the
    // same element.
    const actionsCell = actionButton.parentElement
    expect(actionsCell?.parentElement).toBe(row)
    expect(actionsCell?.contains(titleLink)).toBe(false)
    expect(titleLink.closest('.grid')).toBe(row)
  })
})

/** f11 SPEC §12.3 — "Ready for you to review" and "Your reviews" are fed by the new server-paged queries, not a board-cache filter. */
describe('MyTasksPage — review sections fed from the new f11 queries', () => {
  function setUpBaseMocks() {
    useAuthSession.mockReturnValue({ userId: 1 })
    useUsersQuery.mockReturnValue({
      data: [{ id: 1, userName: 'member1', displayName: 'Member One', role: 'Member', avatarUrl: null, isActive: true }],
    })
    useMoveTaskMutation.mockReturnValue({ mutate: vi.fn() })
    useBoardQuery.mockReturnValue({ isPending: false, isError: false, isSuccess: true, data: emptyBoard([]) })
  }

  it('renders the review queue’s total and a Take review button per row, wired to useTakeReviewMutation', () => {
    setUpBaseMocks()
    const mutate = vi.fn()
    useTakeReviewMutation.mockReturnValue({ mutate, isPending: false, variables: undefined })
    useFinishReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useStepOffReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useReviewQueueListQuery.mockReturnValue({
      isPending: false,
      isError: false,
      data: { result: [reviewTask(10)], pagination: { totalItems: 7, pageNumber: 1, pageSize: 5, totalPages: 2, currentCount: 1 } },
    })
    useMyReviewsQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })

    render(
      <MemoryRouter>
        <MyTasksPage />
      </MemoryRouter>,
    )

    expect(screen.getByText('Ready for you to review')).not.toBeNull()
    // The section header shows the server's real total (7), not just the 1 loaded row.
    expect(screen.getByText('7')).not.toBeNull()

    const button = screen.getByRole('button', { name: 'Take review' })
    button.click()
    expect(mutate).toHaveBeenCalledWith({ taskId: 10, version: 'v1' })
  })

  it('shows "Nothing to review right now." / "You’re not reviewing anything." when both review lists are empty', () => {
    setUpBaseMocks()
    useTakeReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useFinishReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useStepOffReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useReviewQueueListQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: { totalItems: 0, pageNumber: 1, pageSize: 5, totalPages: 0, currentCount: 0 } } })
    useMyReviewsQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })

    render(
      <MemoryRouter>
        <MyTasksPage />
      </MemoryRouter>,
    )

    expect(screen.getByText('Nothing to review right now.')).not.toBeNull()
    expect(screen.getByText('You’re not reviewing anything.')).not.toBeNull()
  })

  it('"Your reviews" offers Finish review (primary) + an overflow menu with Send back and Step off (approved mock) for an unfinished row', () => {
    setUpBaseMocks()
    useTakeReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    const finishMutate = vi.fn()
    const stepOffMutate = vi.fn()
    useFinishReviewMutation.mockReturnValue({ mutate: finishMutate, isPending: false, variables: undefined })
    useStepOffReviewMutation.mockReturnValue({ mutate: stepOffMutate, isPending: false, variables: undefined })
    useReviewQueueListQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })
    useMyReviewsQuery.mockReturnValue({
      isPending: false,
      isError: false,
      data: {
        result: [
          reviewTask(20, {
            reviewer: { id: 1, userName: 'member1' },
            reviewCompletedAt: null,
            canTakeReview: false,
            canFinishReview: true,
            canStepOffReview: true,
            allowedTransitions: [{ status: 'InProgress', operation: 'Move', requiresReason: false, requiresTakeover: false }],
          }),
        ],
        pagination: null,
      },
    })

    render(
      <MemoryRouter>
        <MyTasksPage />
      </MemoryRouter>,
    )

    screen.getByRole('button', { name: 'Finish review' }).click()
    expect(finishMutate).toHaveBeenCalledWith({ taskId: 20, version: 'v1' })

    // Send back/Step off are not their own row buttons any more — both live
    // behind the row's "More actions" menu (approved mock).
    expect(screen.queryByRole('button', { name: 'Step off review' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'More actions' }))
    expect(screen.getByRole('menuitem', { name: 'Send back for rework' })).not.toBeNull()

    fireEvent.click(screen.getByRole('menuitem', { name: 'Step off review' }))
    expect(stepOffMutate).toHaveBeenCalledWith({ taskId: 20, version: 'v1' })
  })

  it('"Your reviews" shows the finished chip + the overflow menu with Send back only (no Step off, ADR 0010) once the review is finished (A1)', () => {
    setUpBaseMocks()
    useTakeReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    const moveMutate = vi.fn()
    useMoveTaskMutation.mockReturnValue({ mutate: moveMutate })
    useFinishReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useStepOffReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useReviewQueueListQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })
    useMyReviewsQuery.mockReturnValue({
      isPending: false,
      isError: false,
      data: {
        result: [
          reviewTask(21, {
            title: 'Review 21',
            assignee: { id: 2, userName: 'member2' },
            reviewer: { id: 1, userName: 'member1' },
            reviewCompletedAt: '2026-11-26T03:12:00Z',
            canTakeReview: false,
            canFinishReview: false,
            canStepOffReview: false,
            allowedTransitions: [{ status: 'InProgress', operation: 'Move', requiresReason: false, requiresTakeover: false }],
          }),
        ],
        pagination: null,
      },
    })

    render(
      <MemoryRouter>
        <MyTasksPage />
      </MemoryRouter>,
    )

    expect(screen.getByText('Finished · waiting for member2')).not.toBeNull()
    expect(screen.queryByRole('button', { name: 'Finish review' })).toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'More actions' }))
    const items = screen.getAllByRole('menuitem')
    expect(items).toHaveLength(1)
    expect(items[0].textContent).toBe('Send back for rework')

    fireEvent.click(items[0])
    expect(moveMutate).toHaveBeenCalledWith({ taskId: 21, toStatus: 'InProgress', version: 'v1', taskTitle: 'Review 21' })
  })

  it('the "⋯" overflow menu is keyboard-operable: Enter opens it, arrow keys move focus, Esc closes and returns focus to the trigger', () => {
    setUpBaseMocks()
    useTakeReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useFinishReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useStepOffReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useReviewQueueListQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })
    useMyReviewsQuery.mockReturnValue({
      isPending: false,
      isError: false,
      data: {
        result: [
          reviewTask(22, {
            reviewer: { id: 1, userName: 'member1' },
            reviewCompletedAt: null,
            canTakeReview: false,
            canFinishReview: true,
            canStepOffReview: true,
            allowedTransitions: [{ status: 'InProgress', operation: 'Move', requiresReason: false, requiresTakeover: false }],
          }),
        ],
        pagination: null,
      },
    })

    render(
      <MemoryRouter>
        <MyTasksPage />
      </MemoryRouter>,
    )

    // A real `<button>` already activates on Enter/Space on its own (native
    // behaviour, nothing this component adds) — `fireEvent.click` here
    // stands in for that; the menu's own keyboard contract (arrow-key roving
    // focus, Esc closes and returns focus) is what this test actually
    // exercises, through the same `document` keydown listener the
    // component itself attaches (`OverflowMenu.tsx`).
    const trigger = screen.getByRole('button', { name: 'More actions' })
    fireEvent.click(trigger)

    const sendBack = screen.getByRole('menuitem', { name: 'Send back for rework' })
    expect(document.activeElement).toBe(sendBack)

    fireEvent.keyDown(document, { key: 'ArrowDown' })
    expect(document.activeElement).toBe(screen.getByRole('menuitem', { name: 'Step off review' }))

    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.queryByRole('menuitem')).toBeNull()
    expect(document.activeElement).toBe(trigger)
  })
})

/** A1 — "Your work in review" (SPEC §12.3): three chip states, Mark Done from `allowedTransitions`. */
describe('MyTasksPage — "Your work in review" chip states and Mark Done (A1)', () => {
  function setUpBaseMocks() {
    useAuthSession.mockReturnValue({ userId: 1 })
    useUsersQuery.mockReturnValue({
      data: [
        { id: 1, userName: 'member1', displayName: 'Member One', role: 'Member', avatarUrl: null, isActive: true },
        { id: 2, userName: 'member2', displayName: 'Lan', role: 'Member', avatarUrl: null, isActive: true },
      ],
    })
    useTakeReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useFinishReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useStepOffReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useReviewQueueListQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })
    useMyReviewsQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })
  }

  function reviewColumnTask(overrides: Partial<TaskSummary>): TaskSummary {
    return reviewTask(30, { assignee: { id: 1, userName: 'member1' }, canTakeReview: false, ...overrides })
  }

  it('shows "Waiting for a reviewer" when there is no reviewer', () => {
    setUpBaseMocks()
    const mutate = vi.fn()
    useMoveTaskMutation.mockReturnValue({ mutate })
    useBoardQuery.mockReturnValue({
      isPending: false,
      isError: false,
      isSuccess: true,
      data: boardWithReview([reviewColumnTask({ reviewer: null, reviewCompletedAt: null, allowedTransitions: [] })]),
    })

    render(
      <MemoryRouter>
        <MyTasksPage />
      </MemoryRouter>,
    )

    expect(screen.getByText('Waiting for a reviewer')).not.toBeNull()
  })

  it('shows "In review by {name}" and no Mark Done button while unfinished', () => {
    setUpBaseMocks()
    useMoveTaskMutation.mockReturnValue({ mutate: vi.fn() })
    useBoardQuery.mockReturnValue({
      isPending: false,
      isError: false,
      isSuccess: true,
      data: boardWithReview([
        reviewColumnTask({ reviewer: { id: 2, userName: 'member2' }, reviewCompletedAt: null, allowedTransitions: [] }),
      ]),
    })

    render(
      <MemoryRouter>
        <MyTasksPage />
      </MemoryRouter>,
    )

    expect(screen.getByText('In review by Lan')).not.toBeNull()
    expect(screen.queryByRole('button', { name: 'Mark Done' })).toBeNull()
  })

  it('shows "Reviewed by {name} — ready for Done" plus a Mark Done button once finished, driven from allowedTransitions', () => {
    setUpBaseMocks()
    const mutate = vi.fn()
    useMoveTaskMutation.mockReturnValue({ mutate })
    useBoardQuery.mockReturnValue({
      isPending: false,
      isError: false,
      isSuccess: true,
      data: boardWithReview([
        reviewColumnTask({
          reviewer: { id: 2, userName: 'member2' },
          reviewCompletedAt: '2026-11-26T03:12:00Z',
          allowedTransitions: [{ status: 'Done', operation: 'Move', requiresReason: false, requiresTakeover: false }],
        }),
      ]),
    })

    render(
      <MemoryRouter>
        <MyTasksPage />
      </MemoryRouter>,
    )

    expect(screen.getByText('Reviewed by Lan — ready for Done')).not.toBeNull()

    const button = screen.getByRole('button', { name: 'Mark Done' })
    button.click()
    expect(mutate).toHaveBeenCalledWith({ taskId: 30, toStatus: 'Done', version: 'v1', taskTitle: 'Review 30' })
  })
})

describe('MyTasksPage — project chip (f12, approved mock section 8)', () => {
  it('shows one neutral chip with the project name on each row, linking to that project\'s board', () => {
    useAuthSession.mockReturnValue({ userId: 1 })
    useUsersQuery.mockReturnValue({ data: [] })
    useMoveTaskMutation.mockReturnValue({ mutate: vi.fn() })
    useTakeReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useFinishReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useStepOffReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useReviewQueueListQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })
    useMyReviewsQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })
    useBoardQuery.mockReturnValue({ isPending: false, isError: false, isSuccess: true, data: emptyBoard([{ ...inProgressTask(5), projectId: 7, projectName: 'Mobile App' }]) })

    render(
      <MemoryRouter>
        <MyTasksPage />
      </MemoryRouter>,
    )

    expect(screen.getByRole('link', { name: 'Mobile App' }).getAttribute('href')).toBe('/projects/7/board')
  })
})

describe('MyTasksPage — Home tabs and project filter (f12 approved shell mock, section 4)', () => {
  function setUp() {
    useAuthSession.mockReturnValue({ userId: 1 })
    useUsersQuery.mockReturnValue({ data: [] })
    useMoveTaskMutation.mockReturnValue({ mutate: vi.fn() })
    useTakeReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useFinishReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useStepOffReviewMutation.mockReturnValue({ mutate: vi.fn(), isPending: false, variables: undefined })
    useReviewQueueListQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })
    useMyReviewsQuery.mockReturnValue({ isPending: false, isError: false, data: { result: [], pagination: null } })
    useProjectsQuery.mockReturnValue({
      data: [
        { id: 1, name: 'Website Redesign', myRole: 'Manager' },
        { id: 7, name: 'Mobile App', myRole: 'Member' },
      ],
    })
    useBoardQuery.mockReturnValue({
      isPending: false,
      isError: false,
      isSuccess: true,
      data: emptyBoard([inProgressTask(1), { ...inProgressTask(2), projectId: 7, projectName: 'Mobile App' }]),
    })
  }

  function renderAt(path: string) {
    render(
      <MemoryRouter initialEntries={[path]}>
        <MyTasksPage />
      </MemoryRouter>,
    )
  }

  it('shows the title TaskFlow and the two tabs as real links, My tasks current', () => {
    setUp()
    renderAt('/my-tasks')

    expect(screen.getByRole('heading', { name: 'TaskFlow' })).not.toBeNull()
    const home = screen.getByRole('navigation', { name: 'Home' })
    expect(within(home).getByRole('link', { name: 'Projects' }).getAttribute('href')).toBe('/projects')
    const mine = within(home).getByRole('link', { name: 'My tasks' })
    expect(mine.getAttribute('href')).toBe('/my-tasks')
    expect(mine.getAttribute('aria-current')).toBe('page')
  })

  it('defaults to All projects (both rows), and a project chip narrows the lists and the query', () => {
    setUp()
    renderAt('/my-tasks')

    expect(screen.getByRole('button', { name: 'All projects' }).getAttribute('aria-pressed')).toBe('true')
    expect(screen.getByText('Task 1')).not.toBeNull()
    expect(screen.getByText('Task 2')).not.toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Mobile App' }))

    expect(screen.getByRole('button', { name: 'Mobile App' }).getAttribute('aria-pressed')).toBe('true')
    expect(screen.queryByText('Task 1')).toBeNull()
    expect(screen.getByText('Task 2')).not.toBeNull()
    expect(useMyReviewsQuery).toHaveBeenLastCalledWith(1, 7)
    expect(useReviewQueueListQuery).toHaveBeenLastCalledWith(7)
  })

  it('reads the filter from ?project= and ignores an id that is not one of my projects', () => {
    setUp()
    renderAt('/my-tasks?project=7')
    expect(screen.getByRole('button', { name: 'Mobile App' }).getAttribute('aria-pressed')).toBe('true')

    cleanup()
    renderAt('/my-tasks?project=999')
    expect(screen.getByRole('button', { name: 'All projects' }).getAttribute('aria-pressed')).toBe('true')
    expect(screen.getByText('Task 1')).not.toBeNull()
  })
})
