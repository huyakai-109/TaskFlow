import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import type { TaskDetail } from '../../../api/types'
import { clearSession, setSession } from '../../../shared/lib/authSession'

import { PropertiesPanel } from './PropertiesPanel'

const { useUsersQuery } = vi.hoisted(() => ({ useUsersQuery: vi.fn() }))

vi.mock('../../../shared/hooks/useUsersQuery', () => ({ useUsersQuery }))

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
  clearSession()
})

function task(): TaskDetail {
  return {
    id: 1,
    projectId: 1,
    title: 'Task 1',
    status: 'Todo',
    priority: 'Normal',
    assignee: null,
    dueDate: null,
    isOverdue: false,
    completedAt: null,
    version: 'v1',
    allowedTransitions: [],
    canTakeOver: false,
    canAssignOthers: false,
    reviewer: null,
    reviewCompletedAt: null,
    canTakeReview: false,
    canFinishReview: false,
    canStepOffReview: false,
    description: null,
    createdAt: '2026-11-01T00:00:00Z',
    createdBy: 7,
    updatedAt: '2026-11-01T00:00:00Z',
  }
}

const noop = () => {}

function renderPanel(task_: TaskDetail, usersData: Array<{ id: number; userName: string; displayName: string | null; role: string; avatarUrl: string | null; isActive: boolean }> = []) {
  setSession([])
  useUsersQuery.mockReturnValue({ data: usersData })

  return render(
    <PropertiesPanel
      task={task_}
      onEditPriority={noop}
      isPriorityPending={false}
      priorityError={null}
      onEditDueDate={noop}
      isDueDatePending={false}
      dueDateError={null}
      onOpenAssigneePicker={noop}
      isAssigneePending={false}
    />,
  )
}

describe('PropertiesPanel — Created row shows the roster display name and an avatar (bug fix 2026-11-22, revised mock pass)', () => {
  it('renders the display name, then the date prefixed with "· ", with an avatar', () => {
    renderPanel(task(), [{ id: 7, userName: 'member1', displayName: 'Lan', role: 'Member', avatarUrl: null, isActive: true }])

    expect(screen.getByText('Lan')).not.toBeNull()
    expect(screen.getByText('· Nov 1, 2026')).not.toBeNull()
    const labelNode = screen.getByText('Created')
    const row = labelNode.parentElement as HTMLElement
    expect(row.querySelector('img, [aria-hidden="true"]')).not.toBeNull()
  })

  it('falls back to userName when the creator has no display name', () => {
    renderPanel(task(), [{ id: 7, userName: 'member1', displayName: null, role: 'Member', avatarUrl: null, isActive: true }])

    expect(screen.getByText('member1')).not.toBeNull()
    expect(screen.getByText('· Nov 1, 2026')).not.toBeNull()
  })
})

/** R3 (2026-11-26, SPEC §12.1): Assignee/Reviewer rows are single-line, avatar + name as siblings. */
describe('PropertiesPanel — Assignee/Reviewer rows are single-line (R3, SPEC §12.1)', () => {
  function rowValueContainer(label: string) {
    const labelNode = screen.getByText(label)
    return labelNode.parentElement?.querySelector(':scope > span:last-child') as HTMLElement
  }

  it('the Assignee row value container is a non-wrapping flex row with avatar and name as siblings', () => {
    renderPanel(
      { ...task(), assignee: { id: 2, userName: 'member2' } },
      [{ id: 2, userName: 'member2', displayName: 'Nguyen Thi Minh Chau', role: 'Member', avatarUrl: null, isActive: true }],
    )

    const container = rowValueContainer('Assignee')
    expect(container.className).toMatch(/\bflex\b/)
    expect(container.className).not.toMatch(/flex-wrap/)

    const avatar = container.querySelector('img, [aria-hidden="true"]')
    const name = screen.getByRole('button', { name: /Nguyen Thi Minh Chau/ })
    expect(avatar).not.toBeNull()
    expect(avatar?.parentElement).toBe(container)
    expect(name.parentElement).toBe(container)
  })

  it('the Reviewer row value container is a non-wrapping flex row with avatar and name as siblings', () => {
    renderPanel(
      { ...task(), status: 'Review', reviewer: { id: 2, userName: 'member2' }, reviewCompletedAt: null },
      [{ id: 2, userName: 'member2', displayName: 'Nguyen Thi Minh Chau', role: 'Member', avatarUrl: null, isActive: true }],
    )

    const container = rowValueContainer('Reviewer')
    expect(container.className).toMatch(/\bflex\b/)
    expect(container.className).not.toMatch(/flex-wrap/)

    const avatar = screen.getByRole('img', { name: /In review by Nguyen Thi Minh Chau/ })
    const name = screen.getByText('Nguyen Thi Minh Chau')
    expect(avatar.parentElement).toBe(container)
    expect(name.parentElement).toBe(container)
  })

  it('no filled chip background remains on the Reviewer row (the ring+badge avatar\'s own tiny corner badge is not this chip)', () => {
    const { container } = renderPanel(
      { ...task(), status: 'Review', reviewer: { id: 2, userName: 'member2' }, reviewCompletedAt: '2026-11-26T03:12:00Z' },
      [{ id: 2, userName: 'member2', displayName: 'Lan', role: 'Member', avatarUrl: null, isActive: true }],
    )

    // The old chip was a `rounded-sm ... px-[var(--space-2)] py-[2px]` filled
    // span; that signature is gone. (`ReviewerAvatar`'s own corner badge also
    // uses a surface background, but it's a different, pre-existing shape —
    // `rounded-pill`, size 11px — not this row's old chip.)
    expect(container.querySelector('.rounded-sm.bg-success-surface')).toBeNull()
    expect(container.querySelector('.rounded-sm.bg-warning-surface')).toBeNull()
    expect(container.querySelector('.rounded-sm.bg-column')).toBeNull()
  })

  it('the Assignee lock hint has an accessible name while the row stays one line', () => {
    renderPanel(
      { ...task(), status: 'Review', assignee: { id: 2, userName: 'member2' } },
      [{ id: 2, userName: 'member2', displayName: 'Lan', role: 'Member', avatarUrl: null, isActive: true }],
    )

    expect(screen.getByRole('img', { name: 'Locked while in Review' })).not.toBeNull()
    expect(screen.getByText('Lan')).not.toBeNull()
  })

  it('a long assignee name is truncated visually but kept in full as the accessible/title text', () => {
    renderPanel(
      { ...task(), assignee: { id: 2, userName: 'member2' } },
      [{ id: 2, userName: 'member2', displayName: 'Nguyen Thi Minh Chau', role: 'Member', avatarUrl: null, isActive: true }],
    )

    const name = screen.getByRole('button', { name: /Nguyen Thi Minh Chau/ })
    expect(name.className).toMatch(/truncate/)
    expect(name.getAttribute('title')).toBe('Nguyen Thi Minh Chau')
    expect(name.textContent).toBe('Nguyen Thi Minh Chau')
  })

  it('a long reviewer name is truncated visually but kept in full as the title text', () => {
    renderPanel(
      { ...task(), status: 'Review', reviewer: { id: 2, userName: 'member2' }, reviewCompletedAt: null },
      [{ id: 2, userName: 'member2', displayName: 'Nguyen Thi Minh Chau', role: 'Member', avatarUrl: null, isActive: true }],
    )

    const name = screen.getByText('Nguyen Thi Minh Chau')
    expect(name.className).toMatch(/truncate/)
    expect(name.getAttribute('title')).toBe('Nguyen Thi Minh Chau')
  })
})

/** AC51 (A1, revised R3) — the three Reviewer states, status word + avatar-ring state, never a filled chip. */
describe('PropertiesPanel — Reviewer row states (A1/R3, SPEC §12.1)', () => {
  it('shows "Needs a reviewer" (warning) and the empty dashed-ring avatar slot when there is no reviewer', () => {
    const { container } = renderPanel({ ...task(), status: 'Review', reviewer: null, reviewCompletedAt: null })

    // "Needs a reviewer" appears twice by design: the visible status word and
    // the avatar's own tooltip (shown on hover/focus) carry the same text.
    expect(screen.getAllByText('Needs a reviewer')).toHaveLength(2)
    expect(screen.getByRole('img', { name: 'Needs a reviewer' })).not.toBeNull()
    expect(container.querySelector('.outline-dashed')).not.toBeNull()
  })

  it('shows the reviewer name + "in review" (warning) when a reviewer has not finished', () => {
    renderPanel(
      { ...task(), status: 'Review', reviewer: { id: 2, userName: 'member2' }, reviewCompletedAt: null },
      [{ id: 2, userName: 'member2', displayName: 'Lan', role: 'Member', avatarUrl: null, isActive: true }],
    )

    const name = screen.getByText('Lan')
    const statusWord = screen.getByText('· in review')
    expect(statusWord).not.toBeNull()
    expect(screen.getByRole('img', { name: 'In review by Lan' })).not.toBeNull()
    // R3 bug fix: the status word is the name's very next sibling — it sits
    // right after the name, not pushed to the row's far right edge by a
    // `flex-1` name that used to stretch to fill the row.
    expect(name.nextElementSibling).toBe(statusWord)
  })

  it('shows the reviewer name + "reviewed" (success) once the review is finished', () => {
    renderPanel(
      { ...task(), status: 'Review', reviewer: { id: 2, userName: 'member2' }, reviewCompletedAt: '2026-11-26T03:12:00Z' },
      [{ id: 2, userName: 'member2', displayName: 'Lan', role: 'Member', avatarUrl: null, isActive: true }],
    )

    expect(screen.getByText('Lan')).not.toBeNull()
    expect(screen.getByText('· reviewed')).not.toBeNull()
    expect(screen.getByRole('img', { name: 'Review finished by Lan' })).not.toBeNull()
  })

  it('adds the "(deactivated)" suffix next to a deactivated reviewer\'s name, finished or not', () => {
    renderPanel(
      { ...task(), status: 'Review', reviewer: { id: 2, userName: 'member2' }, reviewCompletedAt: null },
      [{ id: 2, userName: 'member2', displayName: 'Lan', role: 'Member', avatarUrl: null, isActive: false }],
    )

    expect(screen.getByText('(deactivated)')).not.toBeNull()
    expect(screen.getByRole('img', { name: 'In review by Lan (deactivated)' })).not.toBeNull()
  })
})

describe('PropertiesPanel - Due date row', () => {
  it('shows the date as "Nov 21, 2026" for a reader and keeps the Overdue flag in the row', () => {
    renderPanel({ ...task(), dueDate: '2026-11-21', isOverdue: true })

    expect(screen.getByText('Nov 21, 2026')).not.toBeNull()
    expect(screen.queryByText('2026-11-21')).toBeNull()
    expect(screen.getByText('Overdue').className).toContain('shrink-0')
  })

  it('lets the row wrap, so input, formatted date and Overdue never push past the card', () => {
    renderPanel({ ...task(), dueDate: '2026-11-21', isOverdue: true })

    expect(screen.getByText('Overdue').parentElement!.className).toContain('flex-wrap')
  })
})
