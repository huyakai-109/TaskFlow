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

describe('PropertiesPanel — "Created by" shows the roster display name (bug fix 2026-11-22)', () => {
  it('renders the display name when the creator has one', () => {
    setSession([])
    useUsersQuery.mockReturnValue({
      data: [{ id: 7, userName: 'member1', displayName: 'Lan', role: 'Member', avatarUrl: null, isActive: true }],
    })

    render(
      <PropertiesPanel
        task={task()}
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

    expect(screen.getByText(/by Lan/)).not.toBeNull()
  })

  it('falls back to userName when the creator has no display name', () => {
    setSession([])
    useUsersQuery.mockReturnValue({
      data: [{ id: 7, userName: 'member1', displayName: null, role: 'Member', avatarUrl: null, isActive: true }],
    })

    render(
      <PropertiesPanel
        task={task()}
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

    expect(screen.getByText(/by member1/)).not.toBeNull()
  })
})

/** AC51 (A1) — the three Reviewer chip states, text + icon, deactivated suffix. */
describe('PropertiesPanel — Reviewer row chip (A1, SPEC §12.1)', () => {
  function renderPanel(overrides: Partial<TaskDetail>) {
    setSession([])
    useUsersQuery.mockReturnValue({
      data: [{ id: 2, userName: 'member2', displayName: 'Lan', role: 'Member', avatarUrl: null, isActive: true }],
    })

    render(
      <PropertiesPanel
        task={{ ...task(), status: 'Review', ...overrides }}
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

  it('shows "Needs reviewer" (not "Needs a reviewer") when there is no reviewer', () => {
    renderPanel({ reviewer: null, reviewCompletedAt: null })

    expect(screen.getByText('Needs reviewer')).not.toBeNull()
  })

  it('shows "In review by {name}" when a reviewer has not finished', () => {
    renderPanel({ reviewer: { id: 2, userName: 'member2' }, reviewCompletedAt: null })

    expect(screen.getByText(/In review by Lan/)).not.toBeNull()
  })

  it('shows "Reviewed by {name}" (success style) once the review is finished', () => {
    renderPanel({ reviewer: { id: 2, userName: 'member2' }, reviewCompletedAt: '2026-11-26T03:12:00Z' })

    expect(screen.getByText(/Reviewed by Lan/)).not.toBeNull()
  })

  it('adds the "(deactivated)" suffix for a deactivated reviewer, finished or not', () => {
    useUsersQuery.mockReturnValue({
      data: [{ id: 2, userName: 'member2', displayName: 'Lan', role: 'Member', avatarUrl: null, isActive: false }],
    })
    setSession([])
    render(
      <PropertiesPanel
        task={{ ...task(), status: 'Review', reviewer: { id: 2, userName: 'member2' }, reviewCompletedAt: null }}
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

    expect(screen.getByText('(deactivated)')).not.toBeNull()
  })
})
