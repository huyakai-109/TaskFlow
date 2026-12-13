import { DndContext } from '@dnd-kit/core'
import { cleanup, render, screen } from '@testing-library/react'
import type { ReactNode } from 'react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'

import type { TaskSummary } from '../../../api/types'

import { TaskCard } from './TaskCard'

const { useUsersQuery } = vi.hoisted(() => ({ useUsersQuery: vi.fn() }))
const { useAvatarUrl } = vi.hoisted(() => ({ useAvatarUrl: vi.fn() }))

vi.mock('../../../shared/hooks/useUsersQuery', () => ({ useUsersQuery }))
vi.mock('../../../shared/hooks/useAvatarUrl', () => ({ useAvatarUrl }))

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
})

function wrapper({ children }: { children: ReactNode }) {
  return (
    <MemoryRouter>
      <DndContext onDragEnd={() => {}}>{children}</DndContext>
    </MemoryRouter>
  )
}

function task(overrides: Partial<TaskSummary>): TaskSummary {
  return {
    id: 1,
    projectId: 1,
    title: 'Fix the widget',
    status: 'Review',
    priority: 'Normal',
    assignee: { id: 1, userName: 'member1' },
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
    ...overrides,
  }
}

const noop = () => {}

/**
 * Any match for the old chip's text must live only inside the new
 * `role="tooltip"` element (shown on hover/focus, CSS-hidden otherwise) —
 * never as a second, always-visible chip the way the pre-2026-11-26 design
 * rendered it. ("In review by {name}" is, by the brief's own `aria-label`
 * spec, reused verbatim as the tooltip text for that one state, so a bare
 * "does this text exist at all" assertion would wrongly fail on the tooltip
 * itself — this asserts it exists in exactly the tooltip, nowhere else.)
 */
function expectTextOnlyInTooltip(pattern: RegExp) {
  for (const node of screen.queryAllByText(pattern)) {
    expect(node.closest('[role="tooltip"]')).not.toBeNull()
  }
}

/** AC51 (A1, revised 2026-11-26) — the board card never renders a visible chip for the reviewer state. */
describe('TaskCard — Review column reviewer indicator has no chip text (SPEC.md §12.2)', () => {
  function renderCard(overrides: Partial<TaskSummary>) {
    useUsersQuery.mockReturnValue({
      data: [{ id: 1, userName: 'member1', displayName: 'Mark', role: 'Member', avatarUrl: null, isActive: true }],
    })
    useAvatarUrl.mockReturnValue(null)

    render(<TaskCard task={task(overrides)} onMove={noop} onTakeOver={noop} onTakeReview={noop} />, { wrapper })
  }

  it('renders no visible "Needs reviewer" chip for "needs a reviewer"', () => {
    renderCard({ reviewer: null, reviewCompletedAt: null })

    expectTextOnlyInTooltip(/Needs reviewer/)
    expectTextOnlyInTooltip(/In review by/)
    expectTextOnlyInTooltip(/Reviewed by/)
    expect(screen.getByRole('img', { name: 'Needs a reviewer' })).not.toBeNull()
  })

  it('renders no visible chip for "in review"', () => {
    renderCard({ reviewer: { id: 2, userName: 'member2' }, reviewCompletedAt: null })

    expectTextOnlyInTooltip(/Needs reviewer/)
    expectTextOnlyInTooltip(/In review by/)
    expectTextOnlyInTooltip(/Reviewed by/)
    expect(screen.getByRole('img', { name: 'In review by member2' })).not.toBeNull()
  })

  it('renders no visible chip once the review is finished', () => {
    renderCard({ reviewer: { id: 2, userName: 'member2' }, reviewCompletedAt: '2026-11-26T03:12:00Z' })

    expectTextOnlyInTooltip(/Needs reviewer/)
    expectTextOnlyInTooltip(/In review by/)
    expectTextOnlyInTooltip(/Reviewed by/)
    expect(screen.getByRole('img', { name: 'Review finished by member2' })).not.toBeNull()
  })
})
